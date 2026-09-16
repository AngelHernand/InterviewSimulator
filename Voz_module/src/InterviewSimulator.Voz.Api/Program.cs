using InterviewSimulator.Voz.Api;
using InterviewSimulator.Voz.Core;
using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;
using InterviewSimulator.Voz.Engines;
using MassTransit;
using Microsoft.AspNetCore.Mvc;
using SharedContracts.Events;

var builder = WebApplication.CreateBuilder(args);

// ── Opciones ────────────────────────────────────────────────────────────
builder.Services.Configure<OpcionesReconocimiento>(
    builder.Configuration.GetSection(OpcionesReconocimiento.Seccion));
builder.Services.Configure<OpcionesSintesis>(
    builder.Configuration.GetSection(OpcionesSintesis.Seccion));

// ── Motores ─────────────────────────────────────────────────────────────
// Singleton: cargar los modelos cuesta segundos y varios cientos de megabytes.
// Cada motor atiende una petición a la vez: dos transcripciones o dos síntesis
// simultáneas no terminan antes, solo se reparten la misma CPU.
builder.Services.AddSingleton<IReconocedorVoz, ReconocedorVozWhisper>();
builder.Services.AddSingleton<ISintetizadorVoz, SintetizadorVozSupertonic>();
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
