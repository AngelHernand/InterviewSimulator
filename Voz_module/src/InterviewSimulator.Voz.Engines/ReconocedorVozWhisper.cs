using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Whisper.net;
using Whisper.net.Ggml;

namespace InterviewSimulator.Voz.Engines;

/// <summary>
/// Reconocedor basado en Whisper.net (envoltorio .NET de whisper.cpp).
///
/// Se registra como SINGLETON: cargar el modelo cuesta segundos y varios cientos
/// de megabytes, así que la fábrica se crea una vez y se reutiliza. El
/// procesador, en cambio, se construye por petición, porque no es seguro
/// compartirlo entre hilos.
///
/// Las transcripciones van de una en una. Dos a la vez no terminan antes: se
/// reparten la misma CPU y cada una tarda el doble, con el riesgo de que ambas
/// pasen el tiempo de espera del navegador y se pierdan las dos.
/// </summary>
public sealed class ReconocedorVozWhisper : IReconocedorVoz, IPrecargable, IAsyncDisposable
{
    // whisper.cpp solo acepta PCM a 16 kHz; cualquier otra frecuencia lanza.
    private const int FrecuenciaExigida = 16000;

    // Los tiempos de token vienen en centisegundos, no en TimeSpan.
    private const double CentisegundosPorSegundo = 100.0;

    private readonly OpcionesReconocimiento _opciones;
    private readonly ILogger<ReconocedorVozWhisper> _log;
    private readonly SemaphoreSlim _cerrojoCarga = new(1, 1);
    private readonly SemaphoreSlim _cerrojoProceso = new(1, 1);

    private WhisperFactory? _fabrica;

    public ReconocedorVozWhisper(IOptions<OpcionesReconocimiento> opciones,
                                 ILogger<ReconocedorVozWhisper> log)
    {
        _opciones = opciones.Value;
        _log = log;
    }

    public Task PrecargarAsync(CancellationToken ct = default) => ObtenerFabricaAsync(ct);

    public async Task<ResultadoTranscripcion> TranscribirAsync(Stream wav, CancellationToken ct = default)
    {
        var fabrica = await ObtenerFabricaAsync(ct);

        await _cerrojoProceso.WaitAsync(ct);
        try
        {
            return await TranscribirUnoAsync(fabrica, wav, ct);
        }
        finally
        {
            _cerrojoProceso.Release();
        }
    }

    private int HilosEfectivos => _opciones.Hilos > 0
        ? _opciones.Hilos
        : Math.Max(1, Environment.ProcessorCount / 2);

    private async Task<ResultadoTranscripcion> TranscribirUnoAsync(
        WhisperFactory fabrica, Stream wav, CancellationToken ct)
    {
        var constructor = fabrica.CreateBuilder()
            .WithLanguage(_opciones.Idioma)
            .WithThreads(HilosEfectivos);

        if (_opciones.MarcasPorToken)
            constructor = constructor.WithTokenTimestamps();

        // await using: si la petición se cancela a mitad, el Dispose síncrono lanzaba
        // 'Cannot dispose while processing' y el cómputo nativo seguía corriendo sin
        // dueño, encimado con el turno siguiente. DisposeAsync espera a que termine,
        // y como esto corre dentro del cerrojo, el siguiente turno no se le encima.
        await using var procesador = constructor.Build();
        using var normalizado = ConvertirA16kMono(wav);

        var segmentos = new List<SegmentoTranscrito>();
        var tokens = new List<TokenTranscrito>();
        var texto = new System.Text.StringBuilder();
        double finAudio = 0;

        var reloj = System.Diagnostics.Stopwatch.StartNew();

        await foreach (var seg in procesador.ProcessAsync(normalizado, ct))
        {
            texto.Append(seg.Text);
            finAudio = Math.Max(finAudio, seg.End.TotalSeconds);

            segmentos.Add(new SegmentoTranscrito
            {
                Texto = seg.Text ?? string.Empty,
                Inicio = seg.Start.TotalSeconds,
                Fin = seg.End.TotalSeconds
            });

            if (seg.Tokens is null) continue;

            foreach (var t in seg.Tokens)
            {
                var crudo = t.Text;
                if (string.IsNullOrWhiteSpace(crudo)) continue;

                // Los marcadores especiales del modelo no son habla.
                var limpio = crudo.Trim();
                if (limpio.StartsWith('[') || limpio.StartsWith('<')) continue;

                tokens.Add(new TokenTranscrito
                {
                    Texto = limpio,
                    Inicio = t.Start / CentisegundosPorSegundo,
                    Fin = t.End / CentisegundosPorSegundo,
                    // Whisper marca el inicio de palabra con un espacio a la
                    // izquierda: si no lo trae, este token continúa el anterior.
                    ContinuaPalabra = !crudo.StartsWith(' ')
                });
            }
        }

        reloj.Stop();

        var resultado = new ResultadoTranscripcion
        {
            Texto = texto.ToString().Trim(),
            Segmentos = segmentos,
            Tokens = tokens,
            DuracionAudio = finAudio,
            MilisegundosProceso = reloj.ElapsedMilliseconds,
            Motor = $"whisper.net/{Path.GetFileName(_opciones.RutaModelo)}"
        };

        _log.LogInformation(
            "Transcritos {Segundos:F1} s en {Ms} ms (x{Factor:F1} tiempo real), {Tokens} tokens con marca, {Hilos} hilos",
            resultado.DuracionAudio, resultado.MilisegundosProceso, resultado.FactorTiempoReal, tokens.Count, HilosEfectivos);

        return resultado;
    }

    private async Task<WhisperFactory> ObtenerFabricaAsync(CancellationToken ct)
    {
        if (_fabrica is not null) return _fabrica;

        await _cerrojoCarga.WaitAsync(ct);
        try
        {
            if (_fabrica is not null) return _fabrica;

            var ruta = _opciones.RutaModelo;
            if (!File.Exists(ruta))
            {
                var carpeta = Path.GetDirectoryName(ruta);
                if (!string.IsNullOrEmpty(carpeta)) Directory.CreateDirectory(carpeta);

                _log.LogWarning("No existe {Ruta}; descargando el modelo {Tamano} (solo la primera vez)",
                                ruta, _opciones.Tamano);

                var tipo = _opciones.Tamano.ToLowerInvariant() switch
                {
                    "tiny" => GgmlType.Tiny,
                    "base" => GgmlType.Base,
                    "medium" => GgmlType.Medium,
                    _ => GgmlType.Small
                };

                await using var origen = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(tipo, cancellationToken: ct);
                await using var destino = File.Create(ruta);
                await origen.CopyToAsync(destino, ct);
            }

            var reloj = System.Diagnostics.Stopwatch.StartNew();
            _fabrica = WhisperFactory.FromPath(ruta, new WhisperFactoryOptions
            {
                UseGpu = _opciones.UsarGpu,
                UseFlashAttention = _opciones.FlashAttention
            });
            _log.LogInformation("Modelo {Ruta} cargado en {Ms} ms (gpu={Gpu}, flash attention={Fa}, hilos={Hilos})",
                                ruta, reloj.ElapsedMilliseconds, _opciones.UsarGpu, _opciones.FlashAttention, HilosEfectivos);

            return _fabrica;
        }
        finally
        {
            _cerrojoCarga.Release();
        }
    }

    /// <summary>
    /// Lee un WAV y devuelve sus muestras a 16 kHz y mono, venga como venga.
    /// </summary>
    public static float[] LeerMuestras16kMono(Stream wav)
    {
        if (wav.CanSeek) wav.Seek(0, SeekOrigin.Begin);

        using var lector = new WaveFileReader(wav);
        ISampleProvider muestras = lector.ToSampleProvider();

        if (muestras.WaveFormat.Channels > 1)
            muestras = new StereoToMonoSampleProvider(muestras) { LeftVolume = 0.5f, RightVolume = 0.5f };

        if (muestras.WaveFormat.SampleRate != FrecuenciaExigida)
            muestras = new WdlResamplingSampleProvider(muestras, FrecuenciaExigida);

        var salida = new List<float>();
        var bloque = new float[FrecuenciaExigida];
        int leidas;
        while ((leidas = muestras.Read(bloque, 0, bloque.Length)) > 0)
            salida.AddRange(bloque.AsSpan(0, leidas).ToArray());
        return salida.ToArray();
    }

    /// <summary>
    /// Devuelve el audio como WAV PCM de 16 kHz, mono, 16 bits, venga como venga.
    /// </summary>
    private static MemoryStream ConvertirA16kMono(Stream wav)
    {
        if (wav.CanSeek) wav.Seek(0, SeekOrigin.Begin);

        using var lector = new WaveFileReader(wav);
        ISampleProvider muestras = lector.ToSampleProvider();

        if (muestras.WaveFormat.Channels > 1)
            muestras = new StereoToMonoSampleProvider(muestras) { LeftVolume = 0.5f, RightVolume = 0.5f };

        if (muestras.WaveFormat.SampleRate != FrecuenciaExigida)
            muestras = new WdlResamplingSampleProvider(muestras, FrecuenciaExigida);

        var salida = new MemoryStream();
        WaveFileWriter.WriteWavFileToStream(salida, muestras.ToWaveProvider16());
        salida.Seek(0, SeekOrigin.Begin);
        return salida;
    }

    public ValueTask DisposeAsync()
    {
        _fabrica?.Dispose();
        _cerrojoCarga.Dispose();
        _cerrojoProceso.Dispose();
        return ValueTask.CompletedTask;
    }
}
