using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

// Orquestador "shadow" — Qwen sigue ejecutándose en cada interacción para
// cargar la GPU (métricas de RAM/VRAM/uso), pero la respuesta visible al
// candidato es la de Claude.
//
// Garantías:
// - Qwen siempre se ejecuta hasta el final aunque el request HTTP cierre antes.
//   Esto es por diseño: la generación completa es lo que da carga real para el
//   estudio de rendimiento.
// - El caller (InterviewService, LlmReranker) recibe la salida de Claude. Si
//   Claude falla, esperamos a Qwen y devolvemos su salida como fallback (la
//   entrevista no se interrumpe).
// - Ambas respuestas, latencias, tokens y errores se persisten en JSONL por
//   sesión vía ShadowLogger.
public class HybridChatClient : IChatClient
{
    private readonly OllamaClient _ollama;
    private readonly ClaudeClient _claude;
    private readonly ShadowLogger _shadow;
    private readonly ILogger<HybridChatClient> _logger;

    public HybridChatClient(
        OllamaClient ollama,
        ClaudeClient claude,
        ShadowLogger shadow,
        ILogger<HybridChatClient> logger)
    {
        _ollama = ollama;
        _claude = claude;
        _shadow = shadow;
        _logger = logger;
    }

    public async Task<ChatResult> ChatAsync(ChatRequest request, CancellationToken ct = default)
    {
        // Lanzar Qwen como tarea desacoplada del request HTTP.
        // Usamos CancellationToken.None deliberadamente: si el caller cancela
        // (cliente cierra navegador, timeout HTTP), Qwen DEBE seguir generando
        // hasta el final para que la GPU se cargue como en producción real.
        var qwenTask = Task.Run(async () =>
        {
            try
            {
                return await _ollama.ChatAsync(request, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Qwen shadow falló");
                return new ChatResult { Error = ex.Message };
            }
        }, CancellationToken.None);

        // Claude sí respeta el ct del caller: si el cliente cancela, no
        // tiene sentido seguir gastando tokens.
        ChatResult claudeResult;
        try
        {
            claudeResult = await _claude.ChatAsync(request, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Claude lanzó excepción inesperada");
            claudeResult = new ChatResult { Error = ex.Message };
        }

        // Camino feliz: Claude OK → devolver Claude, loguear Qwen cuando termine.
        if (claudeResult.IsSuccess)
        {
            _ = qwenTask.ContinueWith(t =>
            {
                var qwen = t.IsCompletedSuccessfully
                    ? t.Result
                    : new ChatResult { Error = t.Exception?.GetBaseException().Message ?? "task faulted" };
                _ = LogShadowAsync(request, qwen, claudeResult, winner: "claude");
            }, TaskScheduler.Default);

            return claudeResult;
        }

        // Fallback: Claude falló o devolvió vacío. Esperamos Qwen.
        _logger.LogWarning("Claude no produjo respuesta válida ({Error}); esperando Qwen como fallback",
            claudeResult.Error ?? "(empty)");

        var qwenResult = await qwenTask;
        await LogShadowAsync(request, qwenResult, claudeResult, winner: "qwen-fallback");

        return qwenResult;
    }

    private async Task LogShadowAsync(
        ChatRequest request, ChatResult qwen, ChatResult claude, string winner)
    {
        try
        {
            var lastUser = request.Messages
                .LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase));

            var preview = lastUser?.Content;
            if (preview is { Length: > 300 }) preview = preview[..300] + "…";

            await _shadow.LogAsync(new ShadowLogEntry
            {
                Timestamp = DateTime.UtcNow,
                SessionId = request.SessionId,
                Stage = request.Stage ?? "unknown",
                LastUserMessagePreview = preview,
                MessageCount = request.Messages.Count,
                Winner = winner,
                Qwen = new ShadowSide
                {
                    Content = qwen.Content,
                    LatencyMs = qwen.LatencyMs,
                    PromptTokens = qwen.PromptTokens,
                    CompletionTokens = qwen.CompletionTokens,
                    Model = qwen.Model,
                    Error = qwen.Error
                },
                Claude = new ShadowSide
                {
                    Content = claude.Content,
                    LatencyMs = claude.LatencyMs,
                    PromptTokens = claude.PromptTokens,
                    CompletionTokens = claude.CompletionTokens,
                    Model = claude.Model,
                    Error = claude.Error
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Shadow log falló (no afecta la entrevista)");
        }
    }
}
