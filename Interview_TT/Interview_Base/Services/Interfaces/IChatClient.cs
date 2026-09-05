using Interview_Base.Models.Interview;

namespace Interview_Base.Services.Interfaces;

// Abstracción única que consume el InterviewService y el LlmReranker.
// Implementaciones: OllamaClient (LLM local), ClaudeClient (API Anthropic),
// HybridChatClient (orquestador shadow Qwen + Claude visible).
public interface IChatClient
{
    Task<ChatResult> ChatAsync(ChatRequest request, CancellationToken ct = default);
}
