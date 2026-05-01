using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Interview_Base.Models.Interview;

public class OllamaRequest
{
    // null = "no especificado, usa el default de OllamaClient (config["Ollama:Model"])".
    // Antes era "llama3.1:8b" literal, lo que rompía el override por env var: ??= jamás
    // disparaba porque Model nunca era null, así que la app ignoraba OLLAMA_CHAT_MODEL.
    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("messages")]
    public List<OllamaChatMessage> Messages { get; set; } = new();

    [JsonPropertyName("stream")]
    public bool Stream { get; set; } = false;

    [JsonPropertyName("options")]
    public OllamaOptions? Options { get; set; }
}

public class OllamaChatMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = null!; // "system", "user", "assistant"

    [JsonPropertyName("content")]
    public string Content { get; set; } = null!;
}

public class OllamaOptions
{
    // Nullables: el cliente aplica los defaults solo cuando el caller no especificó
    // valor. Si usáramos sentinels (== 0) un caller que pide intencionalmente
    // Temperature=0.0f para determinismo (ej. LlmReranker) sería sobrescrito a 0.7.
    [JsonPropertyName("temperature")]
    public float? Temperature { get; set; }

    [JsonPropertyName("num_predict")]
    public int? MaxTokens { get; set; }

    [JsonPropertyName("num_ctx")]
    public int? NumCtx { get; set; }
}

public class OllamaResponse
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public OllamaChatMessage? Message { get; set; }

    [JsonPropertyName("done")]
    public bool Done { get; set; }

    [JsonPropertyName("total_duration")]
    public long? TotalDuration { get; set; }

    [JsonPropertyName("eval_count")]
    public int? EvalCount { get; set; }

    [JsonPropertyName("prompt_eval_count")]
    public int? PromptEvalCount { get; set; }

    [JsonPropertyName("done_reason")]
    public string? DoneReason { get; set; }
}
