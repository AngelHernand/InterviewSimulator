namespace SharedContracts.Events;

/// <summary>
/// Evento futuro publicado por MS4 (Voz) cuando una transcripción
/// speech-to-text de un fragmento de audio está lista. No hay consumidores
/// implementados aún; se define aquí para fijar el contrato.
/// </summary>
public record VozTranscripcion
{
    public Guid SessionId { get; init; }
    public Guid AudioId { get; init; }
    public string Texto { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
