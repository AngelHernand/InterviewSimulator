namespace Interview_Base.Models.Interview;

// Tipos provider-agnostic para IChatClient. Permiten que el resto del backend
// no sepa qué modelo está atendiendo (Ollama local, Claude API, o un híbrido).
public class ChatRequest
{
    public List<ChatMessage> Messages { get; set; } = new();
    public float? Temperature { get; set; }
    public int? MaxTokens { get; set; }

    // Metadatos opcionales para el shadow log. Permiten al orquestador híbrido
    // correlacionar Qwen vs Claude por sesión y por etapa sin que el caller
    // tenga que tocar el logger directamente.
    public Guid? SessionId { get; set; }

    // "opener" | "turn" | "evaluation" | "rerank" — etiqueta libre.
    public string? Stage { get; set; }
}

public class ChatMessage
{
    public string Role { get; set; } = null!; // "system" | "user" | "assistant"
    public string Content { get; set; } = null!;
}

public class ChatResult
{
    public string Content { get; set; } = string.Empty;
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
    public long LatencyMs { get; set; }
    public string? Model { get; set; }
    public string? Error { get; set; }

    public bool IsSuccess => string.IsNullOrEmpty(Error)
        && !string.IsNullOrWhiteSpace(Content);
}
