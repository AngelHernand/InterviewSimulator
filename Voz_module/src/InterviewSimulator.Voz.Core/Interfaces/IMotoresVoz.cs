using InterviewSimulator.Voz.Core.Modelos;

namespace InterviewSimulator.Voz.Core.Interfaces;

/// <summary>
/// Convierte audio hablado en texto. Implementación actual: Whisper.net sobre
/// whisper.cpp, en CPU. La interfaz existe para que cambiar de motor (por
/// ejemplo a faster-whisper en la máquina con GPU) no toque nada más.
/// </summary>
public interface IReconocedorVoz
{
    /// <summary>
    /// Transcribe un WAV. El motor se encarga de normalizar frecuencia y
    /// canales; quien llama no tiene que preocuparse por el formato.
    /// </summary>
    Task<ResultadoTranscripcion> TranscribirAsync(Stream wav, CancellationToken ct = default);
}

/// <summary>
/// Convierte texto en audio. Implementación actual: Supertonic 3 servido por
/// sherpa-onnx, en CPU.
/// </summary>
public interface ISintetizadorVoz
{
    /// <summary>
    /// Sintetiza <paramref name="texto"/> con la voz <paramref name="vozSid"/>.
    /// El sid viene de la sesión, no se elige aquí: este servicio no tiene estado.
    /// </summary>
    Task<ResultadoSintesis> SintetizarAsync(string texto, int vozSid, CancellationToken ct = default);
}

/// <summary>
/// Catálogo de voces disponibles y sorteo de la persona del entrevistador.
/// </summary>
public interface ICatalogoVoces
{
    IReadOnlyList<EstiloVoz> Voces { get; }

    IReadOnlyList<EstiloVoz> PorGenero(GeneroVoz genero);

    /// <summary>
    /// Sortea una persona completa: género, voz de ese género y nombre acorde.
    /// Se llama UNA vez por sesión, al configurarla.
    /// </summary>
    PersonaEntrevistador SortearPersona();

    /// <summary>
    /// Sortea una persona de un género ya decidido. Útil cuando el género se
    /// fija a propósito, por ejemplo para un experimento controlado.
    /// </summary>
    PersonaEntrevistador SortearPersona(GeneroVoz genero);
}
