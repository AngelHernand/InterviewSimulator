using System.Text.Json;
using FluentAssertions;
using Interview_Base.DTOs.Interview;
using Interview_Base.Models;
using Interview_Base.Models.Interview;
using Interview_Base.Models.Profiles;
using Interview_Base.Services;
using Interview_Base.Services.Interfaces;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using InterviewSimulator.Voz.Core;

namespace Interview_Base.Tests.Services;

// Pruebas de concurrencia para el Capítulo V (Motor IA).
//
// Validan que el orquestador InterviewService y el LlmReranker mantienen
// integridad bajo carga simultánea — escenario realista cuando varios
// usuarios usan el sistema en paralelo.
//
// Las dependencias externas (cliente LLM, store, Qdrant) se mockean para
// aislar la prueba del entorno; las pruebas con base de datos real exceden
// el alcance de pruebas unitarias y se cubrirían en pruebas E2E.
public class InterviewConcurrencyTests
{
    private static IConfiguration BuildConfig() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Interview:PreguntasTecnicasCount"] = "10",
            ["Interview:DocumentosTecnicosCount"] = "5",
            ["Interview:PreguntasBehavioralCount"] = "5",
            ["Interview:MaxMensajesPorSesion"] = "50",
            ["Interview:MaxDuracionMinutos"] = "120",
            ["Interview:Reranking:PoolMultiplier"] = "4"
        }).Build();

    private static (ITProfile, List<Technology>) BuildProfileAndTechs()
    {
        var area = new ITArea { Id = 1, Name = "Backend", ColorHex = "#000" };
        var profile = new ITProfile
        {
            Id = 10, Name = "Backend Dev", Icon = "x",
            Description = "desc", ITAreaId = 1, Area = area
        };
        var techs = new List<Technology>
        {
            new() { Id = 100, Name = "Java",   Category = "Lang" },
            new() { Id = 101, Name = "Spring", Category = "Fwk" }
        };
        return (profile, techs);
    }

    private static List<QdrantSearchResult> BuildQdrantResults(int n) =>
        Enumerable.Range(0, n).Select(i => new QdrantSearchResult
        {
            Text = $"t{i}", QuestionText = $"q{i}",
            Category = "Technical", DifficultyLevel = "Mid"
        }).ToList();

    [Fact]
    public async Task Configure_SesionesParalelas_DebenAislarseEntreSi()
    {
        // Escenario: 20 usuarios distintos llaman ConfigureInterviewAsync simultáneamente.
        // Cada llamada debe producir una sesión independiente con su propio Id sin
        // que se mezclen datos entre tareas.
        var chat       = new Mock<IChatClient>();
        var qdrant     = new Mock<IQdrantSearchClient>();
        var behavioral = new Mock<IBehavioralQuestionProvider>();
        var store      = new Mock<IInterviewSessionStore>();
        var audit      = new Mock<IAuditService>();
        var profiles   = new Mock<IProfileService>();
        var reranker   = new Mock<IChunkReranker>();
        var publish    = new Mock<IPublishEndpoint>();

        var (profile, techs) = BuildProfileAndTechs();
        profiles.Setup(p => p.LoadForInterviewAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<int>>()))
            .ReturnsAsync((profile, techs, null));

        reranker.SetupGet(r => r.Enabled).Returns(true);
        reranker.Setup(r => r.RerankAsync(It.IsAny<string>(), It.IsAny<List<QdrantSearchResult>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, List<QdrantSearchResult> c, int k, CancellationToken _) => c.Take(k).ToList());

        qdrant.Setup(q => q.SearchAsync(It.IsAny<QdrantSearchRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildQdrantResults(40));

        behavioral.Setup(b => b.GetRandomQuestionsAsync(It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync(new List<BehavioralQuestionContext>());

        var sesionesCreadas = new System.Collections.Concurrent.ConcurrentBag<InterviewSession>();
        store.Setup(s => s.CreateWithTechnologiesAsync(It.IsAny<InterviewSession>(), It.IsAny<IEnumerable<int>>()))
            .ReturnsAsync((InterviewSession s, IEnumerable<int> _) => { sesionesCreadas.Add(s); return s; });

        chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "Bienvenido." });

        var service = new InterviewService(chat.Object, qdrant.Object, behavioral.Object,
            store.Object, audit.Object, profiles.Object, reranker.Object,
            new MisconductDetector(), publish.Object, new CatalogoVocesSupertonic(semilla: 7),
            BuildConfig(), NullLogger<InterviewService>.Instance);

        const int total = 20;
        var tasks = Enumerable.Range(0, total).Select(_ => Task.Run(() =>
            service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
            {
                ProfileId = 10, Level = "Mid",
                SelectedTechnologyIds = new() { 100, 101 }
            }, Guid.NewGuid())
        )).ToArray();

        var results = await Task.WhenAll(tasks);

        results.Should().HaveCount(total);
        results.Should().OnlyContain(r => r.Success);
        sesionesCreadas.Should().HaveCount(total);
        sesionesCreadas.Select(s => s.Id).Distinct().Should().HaveCount(total,
            "todas las sesiones deben tener Ids únicos sin colisión por race condition");
        sesionesCreadas.Select(s => s.UsuarioId).Distinct().Should().HaveCount(total);
    }

    [Fact]
    public async Task Send_EnviosParalelos_SesionesDistintas_TodosDebenCompletar()
    {
        // Escenario: 30 usuarios envían un mensaje simultáneamente, cada uno en su
        // propia sesión. Bajo carga, ningún send debe corromperse o quedar atrapado.
        var chat       = new Mock<IChatClient>();
        var qdrant     = new Mock<IQdrantSearchClient>();
        var behavioral = new Mock<IBehavioralQuestionProvider>();
        var store      = new Mock<IInterviewSessionStore>();
        var audit      = new Mock<IAuditService>();
        var profiles   = new Mock<IProfileService>();
        var reranker   = new Mock<IChunkReranker>();
        var publish    = new Mock<IPublishEndpoint>();

        const int N = 30;
        var sesiones = new Dictionary<Guid, (InterviewSession Sess, Guid UserId, List<InterviewMessage> Msgs)>();
        for (int i = 0; i < N; i++)
        {
            var userId = Guid.NewGuid();
            var sess = new InterviewSession
            {
                Id = Guid.NewGuid(),
                UsuarioId = userId,
                TipoEntrevista = "tecnica",
                Tecnologia = "Java",
                Nivel = "Mid",
                Estado = "EnCurso",
                SystemPrompt = "PROMPT",
                FechaInicio = DateTime.UtcNow,
                DuracionMinutos = 60,
                ContextoRecuperado = JsonSerializer.Serialize(new
                {
                    tecnico = Array.Empty<object>(),
                    documentos = Array.Empty<object>(),
                    behavioral = Array.Empty<object>()
                })
            };
            var msgs = new List<InterviewMessage>
            {
                new() { SessionId = sess.Id, Rol = "system", Contenido = "p", Orden = 0, FechaCreacion = DateTime.UtcNow },
                new() { SessionId = sess.Id, Rol = "entrevistador", Contenido = "Hola", Orden = 1, FechaCreacion = DateTime.UtcNow }
            };
            sesiones[sess.Id] = (sess, userId, msgs);
        }

        store.Setup(s => s.GetByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => sesiones.TryGetValue(id, out var t) ? t.Sess : null);
        store.Setup(s => s.GetMessagesAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => sesiones.TryGetValue(id, out var t) ? t.Msgs : new List<InterviewMessage>());

        chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "Sigamos con la siguiente pregunta." });

        var service = new InterviewService(chat.Object, qdrant.Object, behavioral.Object,
            store.Object, audit.Object, profiles.Object, reranker.Object,
            new MisconductDetector(), publish.Object, new CatalogoVocesSupertonic(semilla: 7),
            BuildConfig(), NullLogger<InterviewService>.Instance);

        var tasks = sesiones.Select(kv => Task.Run(() =>
            service.SendMessageAsync(kv.Key,
                new SendMessageRequestDto { Mensaje = "respuesta" },
                kv.Value.UserId)
        )).ToArray();

        var results = await Task.WhenAll(tasks);

        results.Should().HaveCount(N);
        results.Should().OnlyContain(r => r.Success);
        // Cada sesión recibió exactamente 2 AddMessageAsync (candidato + entrevistador)
        store.Verify(s => s.AddMessageAsync(It.IsAny<Guid>(), It.IsAny<InterviewMessage>()),
            Times.Exactly(N * 2));
    }

    [Fact]
    public async Task Reranker_LlamadasConcurrentes_DebeProducirResultadosConsistentes()
    {
        // El LlmReranker no mantiene estado mutable entre llamadas. Bajo concurrencia,
        // dado el mismo input + mismo mock determinista, todos deben producir el mismo
        // output sin race conditions de lectura/escritura interna.
        var chatMock = new Mock<IChatClient>();
        chatMock.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "[3, 1, 5, 2, 4]" });

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Interview:Reranking:Enabled"] = "true",
            ["Interview:Reranking:MaxChunkChars"] = "300"
        }).Build();
        var reranker = new LlmReranker(chatMock.Object, config, NullLogger<LlmReranker>.Instance);

        var candidates = Enumerable.Range(0, 10).Select(i => new QdrantSearchResult
        {
            Text = $"t{i}", QuestionText = $"q{i}", Category = "Technical", DifficultyLevel = "Mid"
        }).ToList();

        const int N = 50;
        var tasks = Enumerable.Range(0, N)
            .Select(_ => Task.Run(() => reranker.RerankAsync("query", candidates, 5)))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        results.Should().HaveCount(N);
        results.Should().OnlyContain(r => r.Count == 5);
        // Todos producen el mismo orden — sin race condition
        var primerOrden = results[0].Select(r => r.QuestionText).ToList();
        foreach (var r in results)
            r.Select(x => x.QuestionText).Should().BeEquivalentTo(primerOrden,
                opts => opts.WithStrictOrdering());
    }

    [Fact]
    public async Task Send_DosEnviosSimultaneosAMismaSesion_AmbosDebenCompletarSinPerderMensajes()
    {
        // Escenario realista: usuario hace doble-click en "Enviar" — dos requests
        // simultáneos al mismo sessionId. El sistema debe persistir ambos pares
        // sin perder mensajes, aunque el orden absoluto entre ellos pueda variar.
        // (En producción la transacción de la BD garantiza la consistencia final;
        // aquí verificamos que el orquestador no se enreda con sí mismo.)
        var chat       = new Mock<IChatClient>();
        var qdrant     = new Mock<IQdrantSearchClient>();
        var behavioral = new Mock<IBehavioralQuestionProvider>();
        var store      = new Mock<IInterviewSessionStore>();
        var audit      = new Mock<IAuditService>();
        var profiles   = new Mock<IProfileService>();
        var reranker   = new Mock<IChunkReranker>();
        var publish    = new Mock<IPublishEndpoint>();

        var userId = Guid.NewGuid();
        var sess = new InterviewSession
        {
            Id = Guid.NewGuid(),
            UsuarioId = userId,
            TipoEntrevista = "tecnica",
            Tecnologia = "Java",
            Nivel = "Mid",
            Estado = "EnCurso",
            SystemPrompt = "PROMPT",
            FechaInicio = DateTime.UtcNow,
            DuracionMinutos = 60,
            ContextoRecuperado = JsonSerializer.Serialize(new
            {
                tecnico = Array.Empty<object>(),
                documentos = Array.Empty<object>(),
                behavioral = Array.Empty<object>()
            })
        };

        var historialBase = new List<InterviewMessage>
        {
            new() { SessionId = sess.Id, Rol = "system", Contenido = "p", Orden = 0, FechaCreacion = DateTime.UtcNow },
            new() { SessionId = sess.Id, Rol = "entrevistador", Contenido = "Hola", Orden = 1, FechaCreacion = DateTime.UtcNow }
        };

        store.Setup(s => s.GetByIdAsync(sess.Id)).ReturnsAsync(sess);
        store.Setup(s => s.GetMessagesAsync(sess.Id)).ReturnsAsync(historialBase);
        chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "Siguiente pregunta." });

        var service = new InterviewService(chat.Object, qdrant.Object, behavioral.Object,
            store.Object, audit.Object, profiles.Object, reranker.Object,
            new MisconductDetector(), publish.Object, new CatalogoVocesSupertonic(semilla: 7),
            BuildConfig(), NullLogger<InterviewService>.Instance);

        var t1 = Task.Run(() => service.SendMessageAsync(sess.Id,
            new SendMessageRequestDto { Mensaje = "primero" }, userId));
        var t2 = Task.Run(() => service.SendMessageAsync(sess.Id,
            new SendMessageRequestDto { Mensaje = "segundo" }, userId));

        var results = await Task.WhenAll(t1, t2);

        // Ambas llamadas terminan sin excepción
        results.Should().HaveCount(2);
        results.Should().OnlyContain(r => r.Success);
        // Cada llamada persistió 2 mensajes (candidato + entrevistador) → 4 en total
        store.Verify(s => s.AddMessageAsync(It.IsAny<Guid>(), It.IsAny<InterviewMessage>()),
            Times.Exactly(4));
    }
}
