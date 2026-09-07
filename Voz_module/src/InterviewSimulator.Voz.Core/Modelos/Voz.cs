namespace InterviewSimulator.Voz.Core.Modelos;

/// <summary>
/// Género de la voz del entrevistador. Se decide al configurar la sesión y de
/// ahí salen tanto el nombre con el que la IA se presenta como el timbre que
/// se escucha, para que no puedan desalinearse.
/// </summary>
public enum GeneroVoz
{
    Masculino,
    Femenino
}

/// <summary>
/// Una voz concreta del catálogo del sintetizador.
/// </summary>
public record EstiloVoz
{
    /// <summary>Identificador que entiende el motor (speaker id).</summary>
    public int Sid { get; init; }

    /// <summary>Nombre del estilo tal como lo publica el proveedor, ej. "M3".</summary>
    public string Estilo { get; init; } = string.Empty;

    public GeneroVoz Genero { get; init; }

    /// <summary>Descripción del timbre, para poder elegir con criterio.</summary>
    public string Descripcion { get; init; } = string.Empty;
}

/// <summary>
/// La identidad completa del entrevistador de UNA sesión: cómo se llama, de
/// qué género y con qué voz habla.
///
/// Se sortea una sola vez al configurar la entrevista y se guarda. Nunca se
/// deduce del texto que genera el modelo de lenguaje: al revés, el nombre se
/// le IMPONE en el prompt. Así la voz y el nombre no pueden contradecirse,
/// porque nacen de la misma decisión.
///
/// Guardar el Sid es además lo que permite regenerar el audio idéntico de una
/// sesión meses después, que para el reporte del trabajo terminal importa.
/// </summary>
public record PersonaEntrevistador
{
    public string Nombre { get; init; } = string.Empty;
    public GeneroVoz Genero { get; init; }
    public int VozSid { get; init; }
}

/// <summary>
/// Resultado de sintetizar un texto.
/// </summary>
public record ResultadoSintesis
{
    /// <summary>Audio en WAV PCM de 16 bits, listo para reproducir o guardar.</summary>
    public byte[] Wav { get; init; } = Array.Empty<byte>();

    public int FrecuenciaMuestreo { get; init; }

    public double DuracionAudio { get; init; }

    public long MilisegundosProceso { get; init; }

    public int VozSid { get; init; }

    public string Motor { get; init; } = string.Empty;

    /// <summary>
    /// Cuántas veces más rápido que el tiempo real se generó. Debe ser mayor
    /// que 1 con margen, o el entrevistador dejaría huecos de silencio.
    /// </summary>
    public double FactorTiempoReal =>
        MilisegundosProceso <= 0 ? 0 : DuracionAudio * 1000.0 / MilisegundosProceso;
}
