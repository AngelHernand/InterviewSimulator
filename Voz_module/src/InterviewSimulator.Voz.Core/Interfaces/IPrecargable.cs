namespace InterviewSimulator.Voz.Core.Interfaces;

/// <summary>
/// Motor que puede cargar su modelo por adelantado. Sin precarga, el primer
/// turno de la primera entrevista pagaba la carga completa: 12.6 s medidos con
/// Whisper small antes de empezar a transcribir.
/// </summary>
public interface IPrecargable
{
    Task PrecargarAsync(CancellationToken ct = default);
}
