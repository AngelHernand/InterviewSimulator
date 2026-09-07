namespace InterviewSimulator.Voz.Core.Modelos;

/// <summary>
/// Un fragmento de habla con sus tiempos. El motor entrega estos trozos a
/// medida que decodifica; el texto completo es la concatenación de todos.
/// </summary>
public record SegmentoTranscrito
{
    public string Texto { get; init; } = string.Empty;

    /// <summary>Segundos desde el inicio del audio.</summary>
    public double Inicio { get; init; }

    /// <summary>Segundos desde el inicio del audio.</summary>
    public double Fin { get; init; }

    public double Duracion => Fin - Inicio;
}

/// <summary>
/// Un token con marca de tiempo propia. OJO: los motores tipo Whisper trocean
/// en SUBPALABRAS, no en palabras ("tard" + "es"). Antes de contar palabras hay
/// que agruparlos; por eso este tipo se llama token y no palabra.
/// </summary>
public record TokenTranscrito
{
    public string Texto { get; init; } = string.Empty;
    public double Inicio { get; init; }
    public double Fin { get; init; }

    /// <summary>
    /// true cuando el token continúa la palabra anterior en vez de empezar una
    /// nueva. Es lo que permite reconstruir palabras a partir de subpalabras.
    /// </summary>
    public bool ContinuaPalabra { get; init; }
}

/// <summary>
/// Resultado completo de transcribir un fragmento de audio.
/// </summary>
public record ResultadoTranscripcion
{
    public string Texto { get; init; } = string.Empty;

    public IReadOnlyList<SegmentoTranscrito> Segmentos { get; init; } = Array.Empty<SegmentoTranscrito>();

    /// <summary>
    /// Tokens con marca de tiempo. Puede venir vacío: en Whisper.net esta
    /// función está marcada como experimental y no siempre entrega datos.
    /// Todo lo que dependa de esto debe tolerar que falte.
    /// </summary>
    public IReadOnlyList<TokenTranscrito> Tokens { get; init; } = Array.Empty<TokenTranscrito>();

    /// <summary>Duración del audio en segundos.</summary>
    public double DuracionAudio { get; init; }

    /// <summary>Tiempo que tardó el motor, en milisegundos.</summary>
    public long MilisegundosProceso { get; init; }

    /// <summary>Identificador del motor y modelo usados, para trazabilidad.</summary>
    public string Motor { get; init; } = string.Empty;

    /// <summary>
    /// Cuántas veces más rápido que el tiempo real fue la transcripción.
    /// Menor que 1 significa que no alcanza para conversación fluida.
    /// </summary>
    public double FactorTiempoReal =>
        MilisegundosProceso <= 0 ? 0 : DuracionAudio * 1000.0 / MilisegundosProceso;
}
