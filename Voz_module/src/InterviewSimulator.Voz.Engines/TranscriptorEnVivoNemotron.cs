using InterviewSimulator.Voz.Core.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SherpaOnnx;

namespace InterviewSimulator.Voz.Engines;

/// <summary>
/// Reconocimiento en streaming con Nemotron 3.5 ASR (NVIDIA, 0.6B, int8) servido por
/// sherpa-onnx, la misma biblioteca que ya usa la síntesis. Es multilingüe: el idioma
/// se fija por flujo con SetOption("language", ...).
///
/// Singleton: el modelo se carga una vez. Cada conexión tiene su propio flujo; la
/// decodificación se serializa porque la biblioteca nativa no declara ser segura
/// entre hilos y en la práctica hay una sola entrevista a la vez.
/// </summary>
public sealed class TranscriptorEnVivoNemotron : ITranscriptorEnVivo, IPrecargable, IDisposable
{
    private const int FrecuenciaMuestreo = 16000;

    private readonly OpcionesEnVivo _opciones;
    private readonly ILogger<TranscriptorEnVivoNemotron> _log;
    private readonly object _cerrojo = new();

    private OnlineRecognizer? _reconocedor;
    private bool _cargaFallida;
    private bool _desechado;

    public TranscriptorEnVivoNemotron(IOptions<OpcionesEnVivo> opciones, ILogger<TranscriptorEnVivoNemotron> log)
    {
        _opciones = opciones.Value;
        _log = log;
    }

    // Si la carga ya falló una vez (archivos a medias, modelo corrupto) no se vuelve a
    // intentar en cada conexión: el servicio responde "no disponible" y el navegador
    // deja de pedirla. Para reintentar basta reiniciar el contenedor.
    public bool Disponible =>
        _opciones.Habilitado && !_cargaFallida && !_desechado && Directory.Exists(_opciones.DirectorioModelo);

    public Task PrecargarAsync(CancellationToken ct = default)
    {
        if (Disponible)
        {
            lock (_cerrojo) ObtenerReconocedor();
        }
        return Task.CompletedTask;
    }

    public ISesionEnVivo CrearSesion(string? idioma = null)
    {
        if (!Disponible)
            throw new InvalidOperationException("La transcripción en vivo no está disponible.");

        lock (_cerrojo)
        {
            return new Sesion(this, ObtenerReconocedor(), idioma ?? _opciones.Idioma);
        }
    }

    private OnlineRecognizer ObtenerReconocedor()
    {
        ObjectDisposedException.ThrowIf(_desechado, this);
        if (_reconocedor is not null) return _reconocedor;
        if (_cargaFallida) throw new InvalidOperationException("El modelo en vivo no se pudo cargar.");
        try
        {
            return CargarReconocedor();
        }
        catch
        {
            _cargaFallida = true;
            throw;
        }
    }

    private OnlineRecognizer CargarReconocedor()
    {
        var dir = _opciones.DirectorioModelo;
        string Requerido(string patron) =>
            Directory.GetFiles(dir, patron).FirstOrDefault()
            ?? throw new FileNotFoundException($"Falta '{patron}' en {dir}.", patron);

        var config = new OnlineRecognizerConfig();
        config.FeatConfig.SampleRate = FrecuenciaMuestreo;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = Requerido("encoder*.onnx");
        config.ModelConfig.Transducer.Decoder = Requerido("decoder*.onnx");
        config.ModelConfig.Transducer.Joiner = Requerido("joiner*.onnx");
        config.ModelConfig.Tokens = Requerido("tokens.txt");
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.NumThreads = _opciones.Hilos;
        config.ModelConfig.Debug = 0;
        config.DecodingMethod = "greedy_search";
        config.EnableEndpoint = 0;

        var reloj = System.Diagnostics.Stopwatch.StartNew();
        _reconocedor = new OnlineRecognizer(config);
        _log.LogInformation("Modelo en vivo cargado desde {Dir} en {Ms} ms ({Hilos} hilos, idioma {Idioma})",
                            dir, reloj.ElapsedMilliseconds, _opciones.Hilos, _opciones.Idioma);
        return _reconocedor;
    }

    // Con el cerrojo: una decodificación en curso al apagar el servicio usaría memoria
    // nativa ya liberada.
    public void Dispose()
    {
        lock (_cerrojo)
        {
            if (_desechado) return;
            _desechado = true;
            _reconocedor?.Dispose();
            _reconocedor = null;
        }
    }

    private sealed class Sesion : ISesionEnVivo
    {
        private readonly TranscriptorEnVivoNemotron _padre;
        private readonly OnlineRecognizer _reconocedor;
        private readonly string _idioma;
        private OnlineStream _flujo;

        public Sesion(TranscriptorEnVivoNemotron padre, OnlineRecognizer reconocedor, string idioma)
        {
            _padre = padre;
            _reconocedor = reconocedor;
            _idioma = idioma;
            _flujo = NuevoFlujo();
        }

        private OnlineStream NuevoFlujo()
        {
            var flujo = _reconocedor.CreateStream();
            flujo.SetOption("language", _idioma);
            return flujo;
        }

        public string Agregar(float[] muestras)
        {
            lock (_padre._cerrojo)
            {
                ObjectDisposedException.ThrowIf(_padre._desechado, _padre);
                _flujo.AcceptWaveform(FrecuenciaMuestreo, muestras);
                while (_reconocedor.IsReady(_flujo))
                    _reconocedor.Decode(_flujo);
                return _reconocedor.GetResult(_flujo).Text.Trim();
            }
        }

        public string Terminar()
        {
            lock (_padre._cerrojo)
            {
                ObjectDisposedException.ThrowIf(_padre._desechado, _padre);
                // Un poco de silencio al final para que el modelo suelte las últimas palabras
                _flujo.AcceptWaveform(FrecuenciaMuestreo, new float[FrecuenciaMuestreo * 6 / 10]);
                _flujo.InputFinished();
                while (_reconocedor.IsReady(_flujo))
                    _reconocedor.Decode(_flujo);
                return _reconocedor.GetResult(_flujo).Text.Trim();
            }
        }

        public void Reiniciar()
        {
            lock (_padre._cerrojo)
            {
                ObjectDisposedException.ThrowIf(_padre._desechado, _padre);
                // El nuevo primero: si crearlo falla, la sesión conserva un flujo válido
                // y Dispose no libera dos veces el mismo.
                var nuevo = NuevoFlujo();
                var viejo = _flujo;
                _flujo = nuevo;
                viejo.Dispose();
            }
        }

        public void Dispose()
        {
            lock (_padre._cerrojo) _flujo.Dispose();
        }
    }
}
