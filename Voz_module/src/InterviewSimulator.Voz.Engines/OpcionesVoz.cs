namespace InterviewSimulator.Voz.Engines;

/// <summary>
/// Configuración del reconocedor de voz (sección "Voz:Reconocimiento").
/// </summary>
public class OpcionesReconocimiento
{
    public const string Seccion = "Voz:Reconocimiento";

    /// <summary>Ruta del modelo ggml. Si no existe, se descarga al arrancar.</summary>
    public string RutaModelo { get; set; } = "modelos/ggml-small.bin";

    /// <summary>tiny | base | small | medium. Solo se usa si hay que descargar.</summary>
    public string Tamano { get; set; } = "small";

    public string Idioma { get; set; } = "es";

    /// <summary>
    /// Marcas de tiempo por token. Es lo que habilita medir cadencia. En
    /// Whisper.net la función está marcada como experimental, así que puede
    /// venir vacía y todo lo que dependa de ella debe tolerarlo.
    /// </summary>
    public bool MarcasPorToken { get; set; } = true;

    /// <summary>0 = usar todos los núcleos menos uno.</summary>
    public int Hilos { get; set; }

    public bool UsarGpu { get; set; }
}

/// <summary>
/// Configuración del sintetizador (sección "Voz:Sintesis").
/// </summary>
public class OpcionesSintesis
{
    public const string Seccion = "Voz:Sintesis";

    /// <summary>Carpeta con los cuatro .onnx de Supertonic más sus datos.</summary>
    public string DirectorioModelo { get; set; } = "modelos/supertonic";

    /// <summary>
    /// Pasos del estimador vectorial: es la palanca de latencia. Menos pasos,
    /// más rápido y menos fino. 8 es el valor del ejemplo oficial.
    /// </summary>
    public int Pasos { get; set; } = 8;

    public float Velocidad { get; set; } = 1.0f;

    /// <summary>Sin esto el modelo fonemiza el texto como si fuera inglés.</summary>
    public string Idioma { get; set; } = "es";

    public int Hilos { get; set; } = 2;
}
