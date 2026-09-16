using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SherpaOnnx;

namespace InterviewSimulator.Voz.Engines;

/// <summary>
/// Sintetizador basado en Supertonic 3 servido por sherpa-onnx.
///
/// Supertonic no es VITS: son cuatro redes (predictor de duración, codificador
/// de texto, estimador vectorial y vocoder) más un indexador unicode y un banco
/// de estilos. Sale a 44.1 kHz.
///
/// Singleton, por el costo de cargar las cuatro redes. El acceso se serializa
/// con un semáforo porque la biblioteca nativa no declara ser segura entre
/// hilos, y una entrevista genera una frase a la vez de todos modos.
/// </summary>
public sealed class SintetizadorVozSupertonic : ISintetizadorVoz, IPrecargable, IDisposable
{
    private readonly OpcionesSintesis _opciones;
    private readonly ILogger<SintetizadorVozSupertonic> _log;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);

    private OfflineTts? _motor;

    public SintetizadorVozSupertonic(IOptions<OpcionesSintesis> opciones,
                                     ILogger<SintetizadorVozSupertonic> log)
    {
        _opciones = opciones.Value;
        _log = log;
    }

    public async Task PrecargarAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct);
        try
        {
            ObtenerMotor();
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    public async Task<ResultadoSintesis> SintetizarAsync(string texto, int vozSid, CancellationToken ct = default)
    {
        // Lo que no se pronuncia (emojis, comillas, markdown) no llega al modelo: lo
        // leería como ruido o lo deletrearía.
        var hablado = TextoParaVoz.Limpiar(texto);
        if (string.IsNullOrWhiteSpace(hablado))
            throw new ArgumentException("No hay texto que sintetizar.", nameof(texto));

        await _cerrojo.WaitAsync(ct);
        try
        {
            var motor = ObtenerMotor();

            var generacion = new OfflineTtsGenerationConfig
            {
                Sid = vozSid,
                NumSteps = _opciones.Pasos,
                Speed = _opciones.Velocidad
            };
            // Sin esta clave el modelo fonemiza el texto como si fuera inglés.
            generacion.Extra["lang"] = _opciones.Idioma;

            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var audio = motor.GenerateWithConfig(hablado, generacion, null);
            reloj.Stop();

            try
            {
                var wav = AWav(audio);
                var duracion = audio.NumSamples / (double)audio.SampleRate;

                var resultado = new ResultadoSintesis
                {
                    Wav = wav,
                    FrecuenciaMuestreo = audio.SampleRate,
                    DuracionAudio = duracion,
                    MilisegundosProceso = reloj.ElapsedMilliseconds,
                    VozSid = vozSid,
                    Motor = "supertonic-3"
                };

                _log.LogInformation(
                    "Sintetizados {Segundos:F1} s con la voz {Sid} en {Ms} ms (x{Factor:F1} tiempo real), velocidad {Velocidad}, {Hilos} hilos",
                    duracion, vozSid, resultado.MilisegundosProceso, resultado.FactorTiempoReal, _opciones.Velocidad, _opciones.Hilos);

                return resultado;
            }
            finally
            {
                audio.Dispose();
            }
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    private OfflineTts ObtenerMotor()
    {
        if (_motor is not null) return _motor;

        var dir = _opciones.DirectorioModelo;
        if (!Directory.Exists(dir))
            throw new DirectoryNotFoundException($"No existe la carpeta del modelo de voz: {dir}");

        string Requerido(string patron)
        {
            var hallado = Directory.GetFiles(dir, patron).FirstOrDefault();
            if (hallado is null)
                throw new FileNotFoundException($"Falta '{patron}' en {dir}.", patron);
            return hallado;
        }

        var config = new OfflineTtsConfig();
        config.Model.Supertonic.DurationPredictor = Requerido("duration_predictor*.onnx");
        config.Model.Supertonic.TextEncoder = Requerido("text_encoder*.onnx");
        config.Model.Supertonic.VectorEstimator = Requerido("vector_estimator*.onnx");
        config.Model.Supertonic.Vocoder = Requerido("vocoder*.onnx");
        config.Model.Supertonic.TtsJson = Requerido("tts.json");
        config.Model.Supertonic.UnicodeIndexer = Requerido("unicode_indexer*.bin");
        config.Model.Supertonic.VoiceStyle = Requerido("voice*.bin");
        config.Model.NumThreads = _opciones.Hilos;
        config.Model.Debug = 0;
        config.Model.Provider = "cpu";

        var reloj = System.Diagnostics.Stopwatch.StartNew();
        _motor = new OfflineTts(config);
        _log.LogInformation("Modelo de síntesis cargado desde {Dir} en {Ms} ms", dir, reloj.ElapsedMilliseconds);

        return _motor;
    }

    /// <summary>
    /// Empaqueta las muestras en un WAV PCM de 16 bits. Se hace en memoria en
    /// vez de usar SaveToWaveFile porque el servicio devuelve bytes por HTTP,
    /// no escribe archivos.
    /// </summary>
    private static byte[] AWav(OfflineTtsGeneratedAudio audio)
    {
        var muestras = audio.Samples;
        var bytesDatos = muestras.Length * 2;

        using var memoria = new MemoryStream(44 + bytesDatos);
        using var escritor = new BinaryWriter(memoria);

        escritor.Write("RIFF"u8.ToArray());
        escritor.Write(36 + bytesDatos);
        escritor.Write("WAVE"u8.ToArray());
        escritor.Write("fmt "u8.ToArray());
        escritor.Write(16);                                  // tamaño del bloque fmt
        escritor.Write((short)1);                            // PCM sin comprimir
        escritor.Write((short)1);                            // mono
        escritor.Write(audio.SampleRate);
        escritor.Write(audio.SampleRate * 2);                // bytes por segundo
        escritor.Write((short)2);                            // alineación de bloque
        escritor.Write((short)16);                           // bits por muestra
        escritor.Write("data"u8.ToArray());
        escritor.Write(bytesDatos);

        foreach (var m in muestras)
        {
            var recortada = Math.Clamp(m, -1.0f, 1.0f);
            escritor.Write((short)(recortada * short.MaxValue));
        }

        escritor.Flush();
        return memoria.ToArray();
    }

    public void Dispose()
    {
        _motor?.Dispose();
        _cerrojo.Dispose();
    }
}
