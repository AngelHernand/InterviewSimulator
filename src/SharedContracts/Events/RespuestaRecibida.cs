namespace SharedContracts.Events;

/// <summary>
/// Evento publicado cuando el candidato envía una respuesta en una sesión activa.
/// Permite a otros servicios reaccionar en tiempo real (p.ej. análisis de sentimiento,
/// transcripción bidireccional, telemetría).
/// </summary>
public record RespuestaRecibida
{
    public Guid SessionId { get; init; }
    public Guid UserId { get; init; }
    public Guid MensajeId { get; init; }
    public int Orden { get; init; }
    public string Contenido { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
