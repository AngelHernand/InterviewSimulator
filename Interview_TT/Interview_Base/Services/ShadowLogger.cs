using System.Text.Json;
using Interview_Base.Models.Interview;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Interview_Base.Services;

// Persistente JSONL por sesión: una línea por turno con la respuesta de Qwen
// (descartada por el orquestador) y la respuesta de Claude (la que se mostró).
//
// Diseño:
// - Singleton: una sola instancia por proceso, los locks son globales.
// - Append-only, thread-safe vía SemaphoreSlim.
// - Si el directorio no existe, se crea al construir el logger.
// - SessionId null → cubeta separada "qwen-shadow-no-session.jsonl" (rerank
//   ocurre antes de que la sesión se persista en BD).
public class ShadowLogger
{
    private readonly string _logDir;
    private readonly ILogger<ShadowLogger> _logger;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public ShadowLogger(IConfiguration config, ILogger<ShadowLogger> logger)
    {
        _logger = logger;
        _logDir = config["Shadow:LogDirectory"] ?? "logs";
        try
        {
            Directory.CreateDirectory(_logDir);
        }
        catch (Exception ex)
        {
            // Si no podemos crear el directorio, el logger queda inerte (LogAsync
            // escribirá warnings pero no romperá la entrevista).
            _logger.LogWarning(ex, "Shadow: no se pudo crear directorio {Dir}", _logDir);
        }
    }

    public async Task LogAsync(ShadowLogEntry entry)
    {
        var fileName = entry.SessionId.HasValue
            ? $"qwen-shadow-{entry.SessionId.Value}.jsonl"
            : "qwen-shadow-no-session.jsonl";
        var path = Path.Combine(_logDir, fileName);

        string line;
        try
        {
            line = JsonSerializer.Serialize(entry, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Shadow: serialize falló");
            return;
        }

        await _writeLock.WaitAsync();
        try
        {
            await File.AppendAllTextAsync(path, line + Environment.NewLine);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Shadow: append falló a {Path}", path);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}

public class ShadowLogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public Guid? SessionId { get; set; }
    public string Stage { get; set; } = "unknown";

    // Snapshot mínimo del request (último mensaje del usuario) para tener
    // contexto al inspeccionar el log a posteriori sin volcar el historial entero.
    public string? LastUserMessagePreview { get; set; }
    public int MessageCount { get; set; }

    // Cuál de los dos modelos terminó usándose como respuesta visible.
    public string Winner { get; set; } = "claude"; // "claude" | "qwen-fallback"

    public ShadowSide Qwen { get; set; } = new();
    public ShadowSide Claude { get; set; } = new();
}

public class ShadowSide
{
    public string? Content { get; set; }
    public long LatencyMs { get; set; }
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
    public string? Model { get; set; }
    public string? Error { get; set; }
}
