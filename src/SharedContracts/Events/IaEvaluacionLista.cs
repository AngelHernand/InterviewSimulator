namespace SharedContracts.Events;

/// <summary>
/// Evento futuro publicado cuando un modelo de IA especializado
/// (por ejemplo, un evaluador multimodal en MS5) finaliza la evaluación
/// de una sesión. No hay consumidores implementados aún; contrato congelado.
/// </summary>
public record IaEvaluacionLista
{
    public Guid SessionId { get; init; }
    public string EvaluacionJson { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
