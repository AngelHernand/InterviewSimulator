namespace SharedContracts.Events;

/// <summary>
/// Evento publicado por el RAG worker al terminar un batch de procesamiento
/// (clean → chunk → embed → upsert Qdrant). Sirve como señal para otros
/// servicios de que hay nuevo contexto semántico disponible.
/// </summary>
public record RagProcesamientoCompletado
{
    public Guid BatchId { get; init; }
    public int Processed { get; init; }
    public int ChunksGenerated { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
