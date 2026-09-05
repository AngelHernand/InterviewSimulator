using System.Text;
using System.Text.RegularExpressions;
using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

// Re-ranker LLM-as-judge: ordena los candidatos de Qdrant por relevancia al
// query usando una sola llamada al chat client.
//
// Flujo típico desde InterviewService:
//   1) Qdrant devuelve N = topK * PoolMultiplier candidatos (ej. 40).
//   2) Este reranker los ordena por relevancia usando una sola llamada al LLM.
//   3) Se quedan los topK (ej. 10) — esos son los que van al system prompt.
//
// Failure modes (tolerados):
//   - LLM cae o devuelve JSON inválido → retornamos orden original.
//   - El LLM devuelve menos índices que topK → se rellena con los originales.
//   - El LLM devuelve índices fuera de rango o duplicados → se filtran.
public class LlmReranker : IChunkReranker
{
    private readonly IChatClient _chat;
    private readonly ILogger<LlmReranker> _logger;
    private readonly bool _enabled;
    private readonly int _maxChunkChars;

    public bool Enabled => _enabled;

    public LlmReranker(IChatClient chat, IConfiguration config, ILogger<LlmReranker> logger)
    {
        _chat = chat;
        _logger = logger;
        _enabled = !bool.TryParse(config["Interview:Reranking:Enabled"], out var e) || e;  // default true
        _maxChunkChars = int.TryParse(config["Interview:Reranking:MaxChunkChars"], out var mc) ? mc : 300;
    }

    public async Task<List<QdrantSearchResult>> RerankAsync(
        string query,
        List<QdrantSearchResult> candidates,
        int topK,
        CancellationToken ct = default)
    {
        if (!_enabled || candidates.Count <= topK)
            return candidates.Take(topK).ToList();

        try
        {
            var prompt = BuildRerankPrompt(query, candidates);

            var result = await _chat.ChatAsync(new ChatRequest
            {
                Messages = new List<ChatMessage>
                {
                    new()
                    {
                        Role = "system",
                        Content = "Eres un evaluador de relevancia. Ordenas fragmentos según qué tan útiles son para responder una consulta de entrevista técnica. Devuelves EXCLUSIVAMENTE un arreglo JSON de índices, sin texto adicional, sin markdown."
                    },
                    new() { Role = "user", Content = prompt }
                },
                Temperature = 0.0f,
                MaxTokens = 512,
                Stage = "rerank"
            }, ct);

            var response = result.Content;
            var indices = ParseIndices(response, candidates.Count);
            if (indices.Count == 0)
            {
                _logger.LogWarning("Reranker: no pudo parsear índices; usando orden original. Respuesta LLM: {Resp}",
                    response.Length > 100 ? response[..100] + "…" : response);
                return candidates.Take(topK).ToList();
            }

            // Armar el resultado con los índices devueltos (deduplicados, en rango)
            var reranked = indices
                .Select(i => candidates[i])
                .Take(topK)
                .ToList();

            // Si el LLM devolvió menos que topK, padear con los candidatos que no salieron
            if (reranked.Count < topK)
            {
                var seen = new HashSet<QdrantSearchResult>(reranked);
                foreach (var c in candidates)
                {
                    if (reranked.Count >= topK) break;
                    if (seen.Add(c)) reranked.Add(c);
                }
            }

            _logger.LogInformation(
                "Reranker: reduje {InCount} → {OutCount} candidatos (LLM devolvió {LlmCount} índices válidos)",
                candidates.Count, reranked.Count, indices.Count);

            return reranked;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Reranker falló; devolviendo orden original de Qdrant");
            return candidates.Take(topK).ToList();
        }
    }

    private string BuildRerankPrompt(string query, List<QdrantSearchResult> candidates)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Consulta: {query}");
        sb.AppendLine();
        sb.AppendLine("Fragmentos candidatos:");
        for (int i = 0; i < candidates.Count; i++)
        {
            var text = !string.IsNullOrWhiteSpace(candidates[i].QuestionText)
                ? candidates[i].QuestionText
                : candidates[i].Text;
            if (string.IsNullOrEmpty(text)) text = "(sin contenido)";
            text = text.Length > _maxChunkChars ? text[.._maxChunkChars] + "…" : text;
            sb.AppendLine($"{i + 1}. {text}");
        }
        sb.AppendLine();
        sb.AppendLine($"Tarea: ordena los {candidates.Count} fragmentos por relevancia para la consulta, del más relevante al menos relevante.");
        sb.AppendLine($"Formato de salida: un arreglo JSON con los índices (1 a {candidates.Count}). No repitas índices. No incluyas texto adicional.");
        sb.AppendLine($"Ejemplo válido: [3,1,5,2,4]");
        return sb.ToString();
    }

    // Extrae los índices del JSON array que devuelve el LLM. Tolerante a
    // texto extra alrededor (busca el primer [...] y parsea números ahí dentro).
    private static List<int> ParseIndices(string response, int maxCandidateCount)
    {
        var match = Regex.Match(response, @"\[([\d\s,]+)\]");
        if (!match.Success) return new List<int>();

        var raw = match.Groups[1].Value.Split(',');
        var result = new List<int>();
        var seen = new HashSet<int>();
        foreach (var item in raw)
        {
            if (!int.TryParse(item.Trim(), out var n)) continue;
            var idx0 = n - 1; // 1-based → 0-based
            if (idx0 < 0 || idx0 >= maxCandidateCount) continue;
            if (seen.Add(idx0)) result.Add(idx0);
        }
        return result;
    }
}
