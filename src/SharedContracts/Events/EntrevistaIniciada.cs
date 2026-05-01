namespace SharedContracts.Events;

/// <summary>
/// Evento publicado cuando un candidato inicia una nueva sesión de entrevista.
/// Consumido (en el futuro) por MS4 (Voz) para preparar buffers de audio y
/// MS5 (Inmersión) para inicializar el entorno 3D.
/// </summary>
public record EntrevistaIniciada
{
    public Guid SessionId { get; init; }
    public Guid UserId { get; init; }
    public string Tipo { get; init; } = string.Empty;          // "tecnica" | "behavioral" | "mixta"
    public string Tecnologia { get; init; } = string.Empty;    // "csharp", "react", etc.
    public string Nivel { get; init; } = string.Empty;         // "junior" | "mid" | "senior"
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
