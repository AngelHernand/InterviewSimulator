using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

// Cliente de la API Anthropic Messages. Implementa IChatClient para que el resto
// del backend lo trate como cualquier otro motor.
//
// Notas de diseño:
// - El ApiKey se lee de Claude:ApiKey o de la env var ANTHROPIC_API_KEY (la
//   primera que esté presente). Si no hay key, ChatAsync devuelve error en
//   ChatResult — no lanza — para que el orquestador híbrido pueda caer a Qwen.
// - Anthropic separa system del array de messages: los system messages del
//   ChatRequest van al campo top-level "system", cada uno como su propio bloque de
//   texto y en el mismo orden. Los demás roles (user/assistant) van en "messages".
// - Prompt caching del system: la marca cache_control:ephemeral va SOLO en el
//   primer bloque, el prompt base, que es idéntico en toda la sesión. Lo que cambia
//   por turno (la instrucción del turno) va en bloques posteriores, fuera del
//   prefijo cacheado. La caché dura unos 5 minutos y se renueva con cada lectura;
//   si el prompt es demasiado corto para cachearse simplemente no se cachea, sin error.
// - Tier 1M contexto: requiere header anthropic-beta. Habilitable por config.
public class ClaudeClient : IChatClient
{
    private readonly HttpClient _http;
    private readonly ILogger<ClaudeClient> _logger;
    private readonly string? _apiKey;
    private readonly string _model;
    private readonly int _maxTokens;
    private readonly float _temperature;
    private readonly bool _enableExtendedContext;
    private readonly string _extendedContextBetaHeader;
    private readonly string _anthropicVersion;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public ClaudeClient(HttpClient http, IConfiguration config, ILogger<ClaudeClient> logger)
    {
        _http = http;
        _logger = logger;

        // Prioridad: env var (lo más natural para Docker) → appsettings.
        _apiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")
            ?? config["Claude:ApiKey"];

        _model = config["Claude:Model"] ?? "claude-opus-4-7";
        _maxTokens = int.TryParse(config["Claude:MaxTokens"], out var mt) ? mt : 2048;
        _temperature = float.TryParse(config["Claude:Temperature"], out var t) ? t : 0.7f;
        _enableExtendedContext = !bool.TryParse(config["Claude:EnableExtendedContext"], out var ec) || ec;
        _extendedContextBetaHeader = config["Claude:ExtendedContextBetaHeader"] ?? "context-1m-2025-08-07";
        _anthropicVersion = config["Claude:AnthropicVersion"] ?? "2023-06-01";
    }

    public async Task<ChatResult> ChatAsync(ChatRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            _logger.LogWarning("Claude: no hay ANTHROPIC_API_KEY configurada; devolviendo error para fallback");
            return new ChatResult { Error = "ANTHROPIC_API_KEY no configurada" };
        }

        var (systemParts, conversation) = SplitSystemAndMessages(request.Messages);
        if (conversation.Count == 0)
        {
            return new ChatResult { Error = "ChatRequest sin mensajes user/assistant — Claude requiere al menos uno" };
        }

        var body = BuildRequestBody(systemParts, conversation, request);
        var json = JsonSerializer.Serialize(body, JsonOptions);

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "/v1/messages")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Add("x-api-key", _apiKey);
        httpRequest.Headers.Add("anthropic-version", _anthropicVersion);
        if (_enableExtendedContext)
            httpRequest.Headers.Add("anthropic-beta", _extendedContextBetaHeader);

        var sw = Stopwatch.StartNew();
        try
        {
            var response = await _http.SendAsync(httpRequest, ct);
            sw.Stop();

            var responseBody = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Claude HTTP {Status}: {Body}",
                    (int)response.StatusCode,
                    responseBody.Length > 500 ? responseBody[..500] + "…" : responseBody);
                return new ChatResult
                {
                    LatencyMs = sw.ElapsedMilliseconds,
                    Error = $"HTTP {(int)response.StatusCode}: {responseBody}"
                };
            }

            var parsed = JsonSerializer.Deserialize<AnthropicResponse>(responseBody, JsonOptions);
            var text = ExtractText(parsed);

            if (string.IsNullOrWhiteSpace(text))
            {
                _logger.LogWarning("Claude devolvió respuesta vacía. body={Body}",
                    responseBody.Length > 500 ? responseBody[..500] + "…" : responseBody);
                return new ChatResult
                {
                    LatencyMs = sw.ElapsedMilliseconds,
                    Error = "Respuesta vacía de Claude"
                };
            }

            _logger.LogInformation(
                "Claude OK ({Ms} ms): inputTokens={In} outputTokens={Out} cacheRead={CacheRead} cacheCreate={CacheCreate}",
                sw.ElapsedMilliseconds,
                parsed?.Usage?.InputTokens, parsed?.Usage?.OutputTokens,
                parsed?.Usage?.CacheReadInputTokens, parsed?.Usage?.CacheCreationInputTokens);

            return new ChatResult
            {
                Content = text,
                PromptTokens = parsed?.Usage?.InputTokens,
                CompletionTokens = parsed?.Usage?.OutputTokens,
                LatencyMs = sw.ElapsedMilliseconds,
                Model = parsed?.Model ?? _model
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogWarning(ex, "Claude llamada falló tras {Ms} ms", sw.ElapsedMilliseconds);
            return new ChatResult
            {
                LatencyMs = sw.ElapsedMilliseconds,
                Error = ex.Message
            };
        }
    }

    private static (List<string> SystemParts, List<ChatMessage> Conversation) SplitSystemAndMessages(
        List<ChatMessage> messages)
    {
        var systemParts = new List<string>();
        var convo = new List<ChatMessage>();
        foreach (var m in messages)
        {
            if (string.Equals(m.Role, "system", StringComparison.OrdinalIgnoreCase))
            {
                // Anthropic rechaza bloques de texto vacíos
                if (!string.IsNullOrWhiteSpace(m.Content))
                    systemParts.Add(m.Content);
            }
            else
            {
                convo.Add(m);
            }
        }
        return (systemParts, convo);
    }

    private object BuildRequestBody(List<string> systemParts, List<ChatMessage> conversation, ChatRequest request)
    {
        // Un bloque por system message y la marca de caché SOLO en el primero. Si la
        // marca fuera en el último bloque, el prefijo cacheado incluiría la instrucción
        // del turno, que cambia cada vez, y la caché no se leería nunca.
        object[]? systemPayload = null;
        if (systemParts.Count > 0)
        {
            systemPayload = systemParts
                .Select((texto, i) => i == 0
                    ? (object)new { type = "text", text = texto, cache_control = new { type = "ephemeral" } }
                    : new { type = "text", text = texto })
                .ToArray();
        }

        var msgs = conversation.Select(m => new
        {
            role = NormalizeRole(m.Role),
            content = m.Content
        }).ToList();

        // OJO: claude-opus-4-7 (y otros modelos recientes) NO aceptan el parámetro
        // `temperature` — la API responde 400 "temperature is deprecated for this
        // model". Por eso lo OMITIMOS siempre. Si en el futuro Anthropic vuelve a
        // soportarlo o se quiere usar con un modelo legacy, basta con añadir el
        // campo aquí condicionalmente. Para el reranker (que pedía 0.0 buscando
        // determinismo) Claude se comporta razonablemente consistente sin él.
        return new
        {
            model = _model,
            max_tokens = request.MaxTokens ?? _maxTokens,
            system = systemPayload,
            messages = msgs
        };
    }

    private static string NormalizeRole(string role) =>
        role.ToLowerInvariant() switch
        {
            "assistant" or "entrevistador" => "assistant",
            _ => "user"
        };

    private static string ExtractText(AnthropicResponse? response)
    {
        if (response?.Content is null) return string.Empty;
        var sb = new StringBuilder();
        foreach (var block in response.Content)
        {
            if (string.Equals(block.Type, "text", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(block.Text))
            {
                sb.Append(block.Text);
            }
        }
        return sb.ToString();
    }

    // ── DTOs internos para parsear la respuesta de Anthropic ──

    private class AnthropicResponse
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("model")] public string? Model { get; set; }
        [JsonPropertyName("stop_reason")] public string? StopReason { get; set; }
        [JsonPropertyName("content")] public List<AnthropicContentBlock>? Content { get; set; }
        [JsonPropertyName("usage")] public AnthropicUsage? Usage { get; set; }
    }

    private class AnthropicContentBlock
    {
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
    }

    private class AnthropicUsage
    {
        [JsonPropertyName("input_tokens")] public int? InputTokens { get; set; }
        [JsonPropertyName("output_tokens")] public int? OutputTokens { get; set; }
        [JsonPropertyName("cache_creation_input_tokens")] public int? CacheCreationInputTokens { get; set; }
        [JsonPropertyName("cache_read_input_tokens")] public int? CacheReadInputTokens { get; set; }
    }
}
