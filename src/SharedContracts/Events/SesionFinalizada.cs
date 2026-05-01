namespace SharedContracts.Events;

/// <summary>
/// Evento publicado cuando una sesión de entrevista termina (manual, timeout
/// o por alcanzar el máximo de mensajes). Incluye el JSON de evaluación
/// generado por el LLM para que consumidores externos puedan reaccionar
/// (p.ej. generar reportes, dashboards, emails).
/// </summary>
public record SesionFinalizada
{
    public Guid SessionId { get; init; }
    public Guid UserId { get; init; }
    public string EvaluacionJson { get; init; } = string.Empty;
    public int DuracionSegundos { get; init; }
    public int TotalMensajes { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
