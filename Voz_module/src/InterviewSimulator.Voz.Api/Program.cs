using InterviewSimulator.Voz.Api;
using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;
using InterviewSimulator.Voz.Engines;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SharedContracts.Events;
using System.Net.WebSockets;

var builder = WebApplication.CreateBuilder(args);

// ── Opciones ────────────────────────────────────────────────────────────
builder.Services.Configure<OpcionesReconocimiento>(
    builder.Configuration.GetSection(OpcionesReconocimiento.Seccion));
builder.Services.Configure<OpcionesSintesis>(
    builder.Configuration.GetSection(OpcionesSintesis.Seccion));
builder.Services.Configure<OpcionesEnVivo>(
    builder.Configuration.GetSection(OpcionesEnVivo.Seccion));

// ── Motores ─────────────────────────────────────────────────────────────
// Singleton: cargar los modelos cuesta segundos y varios cientos de megabytes.
// Cada motor atiende una petición a la vez: dos transcripciones o dos síntesis
// simultáneas no terminan antes, solo se reparten la misma CPU.
builder.Services.AddSingleton<IReconocedorVoz, ReconocedorVozWhisper>();
builder.Services.AddSingleton<ISintetizadorVoz, SintetizadorVozSupertonic>();
builder.Services.AddSingleton<ITranscriptorEnVivo, TranscriptorEnVivoNemotron>();
builder.Services.AddSingleton<EmisorTicketsEnVivo>();
builder.Services.AddSingleton(sp =>
    new LimiteSesionesEnVivo(sp.GetRequiredService<IOptions<OpcionesEnVivo>>().Value.MaximoSesiones));
builder.Services.AddSingleton<ICatalogoVoces>(_ => new CatalogoVocesSupertonic());

if (builder.Configuration.GetValue("Voz:PrecargarAlIniciar", true))
    builder.Services.AddHostedService<PrecargaModelos>();

// ── Mensajería ──────────────────────────────────────────────────────────
// El contrato VozTranscripcion estaba congelado en SharedContracts desde antes
// de que existiera este servicio; aquí por fin tiene quien lo publique.
var rabbitHost = builder.Configuration["RabbitMq:Host"];
if (!string.IsNullOrWhiteSpace(rabbitHost))
{
    builder.Services.AddMassTransit(x =>
    {
        x.SetKebabCaseEndpointNameFormatter();
        x.UsingRabbitMq((ctx, cfg) =>
        {
            cfg.Host(rabbitHost,
                     ushort.TryParse(builder.Configuration["RabbitMq:Port"], out var p) ? p : (ushort)5672,
                     builder.Configuration["RabbitMq:VirtualHost"] ?? "/",
                     h =>
                     {
                         h.Username(builder.Configuration["RabbitMq:Username"] ?? "guest");
                         h.Password(builder.Configuration["RabbitMq:Password"] ?? "guest");
                     });
            cfg.ConfigureEndpoints(ctx);
        });
    });
}

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// El health check NO carga los modelos a propósito: solo comprueba que los
// archivos estén donde deben. La carga la hace PrecargaModelos en segundo plano.
builder.Services.AddHealthChecks()
    .AddCheck("modelos", () =>
    {
        var dir = builder.Configuration[$"{OpcionesSintesis.Seccion}:DirectorioModelo"] ?? "modelos/supertonic";
        return Directory.Exists(dir)
            ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy()
            : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy($"No existe {dir}");
    }, tags: new[] { "ready" });

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// El servidor manda un ping cada 20 s: sin tráfico, nginx cierra la conexión a los 300 s.
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});

// ── Endpoints ───────────────────────────────────────────────────────────

// Catálogo de voces. El frontend lo usa para mostrar quién habla; el sorteo
// de la persona lo hace Interview_Base, no este servicio.
app.MapGet("/api/voz/voces", (ICatalogoVoces catalogo) =>
{
    var voces = catalogo.Voces.Select(v => new VozResponse
    {
        Sid = v.Sid,
        Estilo = v.Estilo,
        Genero = v.Genero.ToString(),
        Descripcion = v.Descripcion
    }).ToList();

    return Results.Ok(RespuestaVoz<IReadOnlyList<VozResponse>>.Ok(voces));
})
.WithName("ObtenerVoces");

// Candidato -> texto. Devuelve además la cadencia, que sale de las mismas
// marcas de tiempo y no cuesta una segunda pasada.
app.MapPost("/api/voz/transcribir", async (
    IFormFile audio,
    IReconocedorVoz reconocedor,
    IPublishEndpoint? publicador,
    ILoggerFactory logs,
    [FromQuery] Guid? sessionId,
    CancellationToken ct) =>
{
    var log = logs.CreateLogger("Transcribir");

    if (audio is null || audio.Length == 0)
        return Results.BadRequest(RespuestaVoz<TranscripcionResponse>.Fail("No llegó audio."));

    await using var flujo = audio.OpenReadStream();
    using var memoria = new MemoryStream();
    await flujo.CopyToAsync(memoria, ct);
    memoria.Seek(0, SeekOrigin.Begin);

    ResultadoTranscripcion resultado;
    try
    {
        resultado = await reconocedor.TranscribirAsync(memoria, ct);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Falló la transcripción");
        return Results.BadRequest(RespuestaVoz<TranscripcionResponse>.Fail(
            "No se pudo transcribir el audio.", ex.Message));
    }

    var cadencia = CalculadoraCadencia.Calcular(resultado);

    // Publicar nunca debe tumbar la petición: si el broker no está, seguimos.
    if (publicador is not null && sessionId.HasValue)
    {
        try
        {
            await publicador.Publish(new VozTranscripcion
            {
                SessionId = sessionId.Value,
                AudioId = Guid.NewGuid(),
                Texto = resultado.Texto,
                Timestamp = DateTime.UtcNow
            }, ct);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "No se pudo publicar VozTranscripcion; la transcripción sigue siendo válida");
        }
    }

    return Results.Ok(RespuestaVoz<TranscripcionResponse>.Ok(new TranscripcionResponse
    {
        Texto = resultado.Texto,
        DuracionAudio = resultado.DuracionAudio,
        MilisegundosProceso = resultado.MilisegundosProceso,
        FactorTiempoReal = resultado.FactorTiempoReal,
        TokensConMarca = resultado.Tokens.Count,
        Motor = resultado.Motor,
        Cadencia = cadencia is null ? null : new CadenciaResponse
        {
            PalabrasPorMinuto = cadencia.PalabrasPorMinuto,
            Palabras = cadencia.Palabras,
            PausasLargas = cadencia.PausasLargas,
            PausaMasLarga = cadencia.PausaMasLarga,
            SegundosHablando = cadencia.SegundosHablando
        }
    }));
})
.DisableAntiforgery()
.WithName("Transcribir");

// Transcripción en vivo. El navegador pide un ticket con su JWT (esta ruta pasa por la
// autorización del gateway) y lo gasta al abrir el WebSocket, que no puede llevar la
// cabecera Authorization. Si el modelo no está instalado, la entrevista sigue igual,
// solo sin el texto en vivo.
app.MapPost("/api/voz/vivo/ticket", (ITranscriptorEnVivo enVivo, EmisorTicketsEnVivo tickets) =>
    enVivo.Disponible
        ? Results.Ok(RespuestaVoz<TicketEnVivoResponse>.Ok(new TicketEnVivoResponse { Ticket = tickets.Emitir() }))
        : Results.BadRequest(RespuestaVoz<TicketEnVivoResponse>.Fail("La transcripción en vivo no está disponible.")))
.WithName("TicketEnVivo");

app.Map("/api/voz/vivo", async (
    HttpContext http,
    ITranscriptorEnVivo enVivo,
    EmisorTicketsEnVivo tickets,
    LimiteSesionesEnVivo limite,
    IOptions<OpcionesEnVivo> opciones,
    ILoggerFactory logs) =>
{
    if (!http.WebSockets.IsWebSocketRequest)
        return Results.BadRequest(RespuestaVoz<object>.Fail("Se esperaba una conexión WebSocket."));
    if (!enVivo.Disponible)
        return Results.BadRequest(RespuestaVoz<object>.Fail("La transcripción en vivo no está disponible."));
    if (!tickets.Canjear(http.Request.Query["ticket"]))
        return Results.Unauthorized();
    if (!limite.IntentarEntrar())
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

    var log = logs.CreateLogger("TranscripcionEnVivo");
    try
    {
        // La sesión se crea ANTES de aceptar: si el modelo no carga, el navegador recibe
        // un 503 en vez de una conexión que se cae nada más abrirse.
        ISesionEnVivo sesion;
        try
        {
            sesion = enVivo.CrearSesion();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "No se pudo crear la sesión en vivo");
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        using (sesion)
        {
            using var socket = await http.WebSockets.AcceptWebSocketAsync();
            try
            {
                var sinAudio = TimeSpan.FromSeconds(Math.Max(5, opciones.Value.SegundosSinAudio));
                await ConexionEnVivo.AtenderAsync(socket, sesion, sinAudio, http.RequestAborted);
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
            {
                // El navegador cerró sin despedirse (pausa, recarga): no es un error.
                log.LogDebug(ex, "Conexión en vivo cerrada por el cliente");
            }
        }
        return Results.Empty;
    }
    finally
    {
        limite.Salir();
    }
})
.WithName("TranscripcionEnVivo");

// Diagnóstico, solo en desarrollo: simula una transcripción en vivo alimentando el
// WAV en tramos, como llegaría desde el navegador, y mide cuánto tarda cada tramo.
if (app.Environment.IsDevelopment())
{
    app.MapPost("/api/voz/vivo/medir", (
        IFormFile audio,
        ITranscriptorEnVivo enVivo,
        [FromQuery] int? tramoMs,
        [FromQuery] string? idioma) =>
    {
        if (!enVivo.Disponible)
            return Results.BadRequest(RespuestaVoz<object>.Fail("La transcripción en vivo no está disponible."));

        using var flujo = audio.OpenReadStream();
        var muestras = ReconocedorVozWhisper.LeerMuestras16kMono(flujo);
        if (muestras.Length == 0 || muestras.Length > 16000 * 600)
            return Results.BadRequest(RespuestaVoz<object>.Fail("El audio debe durar entre 0 y 10 minutos."));
        var porTramo = Math.Clamp(tramoMs ?? 96, 20, 2000) * 16;

        var carga = System.Diagnostics.Stopwatch.StartNew();
        using var sesion = enVivo.CrearSesion(idioma);
        carga.Stop();

        var tiempos = new List<double>();
        double? primerTexto = null;
        var total = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < muestras.Length; i += porTramo)
        {
            var tramo = muestras.AsSpan(i, Math.Min(porTramo, muestras.Length - i)).ToArray();
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var parcial = sesion.Agregar(tramo);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            if (primerTexto is null && !string.IsNullOrWhiteSpace(parcial))
                primerTexto = (i + tramo.Length) / 16000.0;
        }
        var final = sesion.Terminar();
        total.Stop();

        var segundosAudio = muestras.Length / 16000.0;
        return Results.Ok(new
        {
            segundosAudio,
            msTotal = total.ElapsedMilliseconds,
            factorTiempoReal = segundosAudio * 1000 / Math.Max(1, total.ElapsedMilliseconds),
            msCrearSesion = carga.ElapsedMilliseconds,
            tramos = tiempos.Count,
            msTramoPromedio = tiempos.Average(),
            msTramoMaximo = tiempos.Max(),
            segundosDeAudioHastaPrimerTexto = primerTexto,
            texto = final
        });
    })
    .DisableAntiforgery();
}

// Entrevistador -> audio. Devuelve el WAV directo para que el navegador lo
// reproduzca sin pasos intermedios.
app.MapPost("/api/voz/sintetizar", async (
    SintetizarRequest peticion,
    ISintetizadorVoz sintetizador,
    ILoggerFactory logs,
    CancellationToken ct) =>
{
    var log = logs.CreateLogger("Sintetizar");

    if (string.IsNullOrWhiteSpace(peticion.Texto))
        return Results.BadRequest(RespuestaVoz<object>.Fail("No hay texto que sintetizar."));

    try
    {
        var resultado = await sintetizador.SintetizarAsync(peticion.Texto, peticion.VozSid, ct);
        return Results.File(resultado.Wav, "audio/wav", "entrevistador.wav");
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Falló la síntesis para la sesión {SessionId}", peticion.SessionId);
        return Results.BadRequest(RespuestaVoz<object>.Fail("No se pudo sintetizar el texto.", ex.Message));
    }
})
.WithName("Sintetizar");

app.Run();

// Necesario para las pruebas de integración con WebApplicationFactory.
public partial class Program;
