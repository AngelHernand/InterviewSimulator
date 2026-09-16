using System.Diagnostics;
using System.Text.Json;
using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

public class OllamaClient : IOllamaClient, IChatClient
{
    private readonly HttpClient _http;
    private readonly ILogger<OllamaClient> _logger;
    private readonly string _model;
    private readonly float _temperature;
    private readonly int _maxTokens;
    private readonly int _numCtx;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public OllamaClient(HttpClient http, IConfiguration config, ILogger<OllamaClient> logger)
    {
        _http = http;
        _logger = logger;
        _model = config["Ollama:Model"] ?? "llama3.1:8b";
        _temperature = float.TryParse(config["Ollama:Temperature"], out var temp) ? temp : 0.7f;
        _maxTokens = int.TryParse(config["Ollama:MaxTokens"], out var max) ? max : 1024;
        _numCtx = int.TryParse(config["Ollama:NumCtx"], out var nc) ? nc : 16384;
    }

    public async Task<string> GenerateAsync(OllamaRequest request, CancellationToken ct = default)
    {
        var (content, _, _, _) = await CallOllamaAsync(request, ct);
        return content;
    }

    // El orquestador manda el prompt base y la instrucción del turno como system
    // messages separados, para que Claude cachee el primero. El modelo local se probó
    // con un solo system (con un system aparte, Llama 3.1 llegó a emitir EOS de
    // inmediato), así que aquí se vuelven a unir: la instrucción ya trae su separador
    // al inicio y la concatenación reproduce exactamente la cadena de antes.
    private static List<ChatMessage> FusionarSystemConsecutivos(List<ChatMessage> mensajes)
    {
        var resultado = new List<ChatMessage>();
        foreach (var m in mensajes)
        {
            var anterior = resultado.Count > 0 ? resultado[^1] : null;
            if (anterior is not null && m.Role == "system" && anterior.Role == "system")
                resultado[^1] = new ChatMessage { Role = "system", Content = anterior.Content + m.Content };
            else
                resultado.Add(m);
        }
        return resultado;
    }

    // Implementación de IChatClient. Traduce ChatRequest → OllamaRequest y devuelve
    // ChatResult con métricas (latencia, tokens) que el shadow logger necesita.
    public async Task<ChatResult> ChatAsync(ChatRequest request, CancellationToken ct = default)
    {
        var ollamaReq = new OllamaRequest
        {
            Messages = FusionarSystemConsecutivos(request.Messages)
                .Select(m => new OllamaChatMessage { Role = m.Role, Content = m.Content })
                .ToList(),
            Options = new OllamaOptions
            {
                Temperature = request.Temperature,
                MaxTokens = request.MaxTokens
            }
        };

        var sw = Stopwatch.StartNew();
        try
        {
            var (content, promptTokens, evalTokens, model) = await CallOllamaAsync(ollamaReq, ct);
            sw.Stop();
            return new ChatResult
            {
                Content = content,
                PromptTokens = promptTokens,
                CompletionTokens = evalTokens,
                LatencyMs = sw.ElapsedMilliseconds,
                Model = model
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogWarning(ex, "Ollama ChatAsync falló tras {Ms} ms", sw.ElapsedMilliseconds);
            return new ChatResult
            {
                LatencyMs = sw.ElapsedMilliseconds,
                Error = ex.Message
            };
        }
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync("/api/tags", ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ollama no está disponible en {BaseAddress}", _http.BaseAddress);
            return false;
        }
    }

    private async Task<(string Content, int? PromptTokens, int? EvalTokens, string Model)> CallOllamaAsync(
        OllamaRequest request, CancellationToken ct)
    {
        // Aplicar configuración por defecto solo si el caller no especificó valor.
        // Usamos null como "no especificado" en vez de 0 — antes Temperature=0.0f
        // (el LlmReranker lo pide intencionalmente para determinismo) era tratado como
        // "no especificado" y se sobrescribía a 0.7f, rompiendo el ranking.
        request.Model ??= _model;
        request.Options ??= new OllamaOptions();
        request.Options.Temperature ??= _temperature;
        request.Options.MaxTokens ??= _maxTokens;
        request.Options.NumCtx ??= _numCtx;

        _logger.LogInformation("Enviando solicitud a Ollama (modelo: {Model}, mensajes: {Count})",
            request.Model, request.Messages.Count);

        var json = JsonSerializer.Serialize(request, JsonOptions);
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _http.PostAsync("/api/chat", content, ct);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadAsStringAsync(ct);
        var ollamaResponse = JsonSerializer.Deserialize<OllamaResponse>(responseBody, JsonOptions);

        if (ollamaResponse?.Message?.Content is null || string.IsNullOrWhiteSpace(ollamaResponse.Message.Content))
        {
            _logger.LogWarning(
                "Ollama devolvió respuesta vacía. promptTokens={Prompt} evalTokens={Eval} doneReason={Reason} bodyPreview={Body}",
                ollamaResponse?.PromptEvalCount,
                ollamaResponse?.EvalCount,
                ollamaResponse?.DoneReason ?? "(null)",
                responseBody.Length > 500 ? responseBody[..500] + "…" : responseBody);
            return (string.Empty, ollamaResponse?.PromptEvalCount, ollamaResponse?.EvalCount, request.Model);
        }

        _logger.LogInformation(
            "Respuesta de Ollama recibida: promptTokens={Prompt} evalTokens={Eval} doneReason={Reason}",
            ollamaResponse.PromptEvalCount, ollamaResponse.EvalCount, ollamaResponse.DoneReason);

        return (ollamaResponse.Message.Content, ollamaResponse.PromptEvalCount, ollamaResponse.EvalCount, request.Model);
    }
}
