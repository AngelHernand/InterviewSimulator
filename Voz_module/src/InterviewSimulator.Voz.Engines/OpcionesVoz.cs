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

    /// <summary>
    /// 0 = automático: la mitad de los procesadores lógicos, que con SMT son los
    /// núcleos físicos. Antes el automático usaba todos menos uno (15 en un Ryzen
    /// de 8 núcleos). Medido en el contenedor con 31 s de audio, Ryzen 7 5800HS
    /// conectado a corriente y flash attention: 4 hilos 8.7 s, 6 hilos 6.6 s,
    /// 8 hilos 6.8 s, 15 hilos 7.1 s con más variación entre corridas.
    /// </summary>
    public int Hilos { get; set; }

    public bool UsarGpu { get; set; }

    /// <summary>
    /// Atención optimizada de whisper.cpp. Es el valor por omisión de whisper.cpp
    /// desde la v1.8.0, pero Whisper.net 1.9.1 la apaga si no se pide. Es atención
    /// exacta: no cambia el resultado, solo cómo se calcula.
    /// </summary>
    public bool FlashAttention { get; set; } = true;
}

/// <summary>
/// Configuración del reconocimiento en vivo (sección "Voz:EnVivo").
/// </summary>
public class OpcionesEnVivo
{
    public const string Seccion = "Voz:EnVivo";

    public bool Habilitado { get; set; } = true;

    /// <summary>Carpeta con encoder, decoder, joiner y tokens.txt del modelo streaming.</summary>
    public string DirectorioModelo { get; set; } = "modelos/nemotron";

    /// <summary>
    /// Locale de Nemotron 3.5. Para español lista es-US y es-ES; es-US es el más
    /// cercano al español de México.
    /// </summary>
    public string Idioma { get; set; } = "es-US";

    public int Hilos { get; set; } = 2;

    /// <summary>
    /// Conexiones en vivo abiertas a la vez. Todas comparten un solo cerrojo de
    /// decodificación: sin tope, un cliente abriendo muchas frenaría a los demás.
    /// </summary>
    public int MaximoSesiones { get; set; } = 4;

    /// <summary>
    /// Sin audio durante este tiempo se suelta la conexión; el navegador vuelve a
    /// conectar cuando el candidato habla otra vez.
    /// </summary>
    public int SegundosSinAudio { get; set; } = 120;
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

    /// <summary>
    /// Mayor que 1 habla más rápido: el motor divide entre este valor la duración
    /// de cada fragmento. Supertonic recomienda de 0.9 a 1.5. Con 1.2 la misma frase
    /// pasa de 32.0 s a 26.7 s de audio, y transcribiéndola de vuelta con Whisper el
    /// error quedó en 0-3 % en 4 muestras, igual que a 1.15 y 1.25.
    /// </summary>
    public float Velocidad { get; set; } = 1.2f;

    /// <summary>Sin esto el modelo fonemiza el texto como si fuera inglés.</summary>
    public string Idioma { get; set; } = "es";

    public int Hilos { get; set; } = 2;
}
