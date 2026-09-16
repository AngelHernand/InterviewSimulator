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

// Pruebas de integración del orquestador InterviewService.
//
// Mockean las dependencias externas (cliente LLM, Qdrant, Behavioral, store,
// publish, audit, profiles) para verificar el flujo completo del Capítulo V:
//   - ConfigureInterviewAsync: pipeline Qdrant → Reranker → Behavioral → opener LLM
//   - SendMessageAsync: schedule de turnos T2-T6, T7-T11, T12 + retry escalonado
//   - EndInterviewAsync: parsing JSON evaluación + fallback + idempotencia
//   - Detección de cierre: regex tolerante + auto-marker LooksLikeFarewell
public class InterviewServiceTests
{
    private readonly Mock<IChatClient> _chat = new();
    private readonly Mock<IQdrantSearchClient> _qdrant = new();
    private readonly Mock<IBehavioralQuestionProvider> _behavioral = new();
    private readonly Mock<IInterviewSessionStore> _store = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly Mock<IProfileService> _profiles = new();
    private readonly Mock<IChunkReranker> _reranker = new();
    private readonly Mock<IPublishEndpoint> _publish = new();

    private static IConfiguration BuildConfig(Dictionary<string, string?>? extra = null)
    {
        var valores = new Dictionary<string, string?>
        {
            ["Interview:PreguntasTecnicasCount"] = "10",
            ["Interview:DocumentosTecnicosCount"] = "5",
            ["Interview:PreguntasBehavioralCount"] = "5",
            ["Interview:MaxMensajesPorSesion"] = "50",
            ["Interview:MaxDuracionMinutos"] = "120",
            ["Interview:Reranking:PoolMultiplier"] = "4"
        };
        if (extra is not null)
            foreach (var (clave, valor) in extra) valores[clave] = valor;
        return new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
    }

    private InterviewService BuildService(Dictionary<string, string?>? extra = null) => new(
        _chat.Object, _qdrant.Object, _behavioral.Object,
        _store.Object, _audit.Object, _profiles.Object,
        _reranker.Object, new MisconductDetector(), _publish.Object, new CatalogoVocesSupertonic(semilla: 7),
        BuildConfig(extra), NullLogger<InterviewService>.Instance);

    // ── Helpers de seeding ──────────────────────────────────

    private static (ITProfile profile, List<Technology> techs) BuildProfileAndTechs()
    {
        var area = new ITArea { Id = 1, Name = "Backend", ColorHex = "#0000FF" };
        var profile = new ITProfile
        {
            Id = 10, Name = "Backend Developer", Icon = "code",
            Description = "Desarrolla APIs y servicios", ITAreaId = 1, Area = area
        };
        var techs = new List<Technology>
        {
            new() { Id = 100, Name = "Java",   Category = "Language" },
            new() { Id = 101, Name = "Spring", Category = "Framework" }
        };
        return (profile, techs);
    }

    private static List<QdrantSearchResult> BuildQdrantResults(int n)
    {
        var list = new List<QdrantSearchResult>();
        for (int i = 0; i < n; i++)
            list.Add(new QdrantSearchResult
            {
                Text = $"texto {i}",
                QuestionText = $"pregunta tecnica {i}",
                Category = "Technical",
                DifficultyLevel = "Mid"
            });
        return list;
    }

    private static List<BehavioralQuestionContext> BuildBehavioralResults(int n)
    {
        var list = new List<BehavioralQuestionContext>();
        for (int i = 0; i < n; i++)
            list.Add(new BehavioralQuestionContext
            {
                QuestionText = $"Cuéntame de una vez que... ({i})",
                Category = "Liderazgo",
                Competency = $"Comp{i}",
                Difficulty = "Mid",
                EvaluationCriteria = new() { "criterio 1", "criterio 2" },
                RedFlags = new() { "flag 1" }
            });
        return list;
    }

    // ══════════════════════════════════════════════════════════
    //  ConfigureInterviewAsync
    // ══════════════════════════════════════════════════════════

    [Fact]
    public async Task Configure_NivelInvalido_DebeFallarRapido()
    {
        var service = BuildService();

        var result = await service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
        {
            ProfileId = 10, Level = "Pro", SelectedTechnologyIds = new() { 100 }
        }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("Junior");
    }

    [Fact]
    public async Task Configure_TipoEntrevistaInvalido_DebeFallar()
    {
        var service = BuildService();

        var result = await service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
        {
            ProfileId = 10, Level = "Mid", SelectedTechnologyIds = new() { 100 },
            TipoEntrevista = "loquesea"
        }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("tecnica");
    }

    [Fact]
    public async Task Configure_PerfilInvalido_DebeFallar()
    {
        _profiles.Setup(p => p.LoadForInterviewAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<int>>()))
            .ReturnsAsync((null!, new List<Technology>(), "Perfil no encontrado"));
        var service = BuildService();

        var result = await service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
        {
            ProfileId = 999, Level = "Mid", SelectedTechnologyIds = new() { 100 }
        }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Perfil no encontrado");
    }

    [Fact]
    public async Task Configure_FlujoFeliz_DebeOrquestarYCrearSesion()
    {
        var (profile, techs) = BuildProfileAndTechs();
        _profiles.Setup(p => p.LoadForInterviewAsync(10, "Mid", It.IsAny<IReadOnlyList<int>>()))
            .ReturnsAsync((profile, techs, null));

        _reranker.SetupGet(r => r.Enabled).Returns(true);
        _qdrant.Setup(q => q.SearchAsync(It.IsAny<QdrantSearchRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildQdrantResults(40));
        _reranker.Setup(r => r.RerankAsync(It.IsAny<string>(), It.IsAny<List<QdrantSearchResult>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, List<QdrantSearchResult> cands, int k, CancellationToken _) =>
                cands.Take(k).ToList());

        _behavioral.Setup(b => b.GetRandomQuestionsAsync(5, "Mid"))
            .ReturnsAsync(BuildBehavioralResults(5));

        InterviewSession? sesionCreada = null;
        _store.Setup(s => s.CreateWithTechnologiesAsync(It.IsAny<InterviewSession>(), It.IsAny<IEnumerable<int>>()))
            .Callback<InterviewSession, IEnumerable<int>>((s, _) => sesionCreada = s)
            .ReturnsAsync((InterviewSession s, IEnumerable<int> _) => s);

        _chat.Setup(c => c.ChatAsync(It.Is<ChatRequest>(r => r.Stage == "opener"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "Hola, bienvenido. Cuéntame de tu experiencia." });

        var service = BuildService();

        var result = await service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
        {
            ProfileId = 10, Level = "Mid", SelectedTechnologyIds = new() { 100, 101 }
        }, Guid.NewGuid());

        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        sesionCreada.Should().NotBeNull();
        sesionCreada!.Estado.Should().Be("EnCurso");
        sesionCreada.ITProfileId.Should().Be(10);
        sesionCreada.SystemPrompt.Should().Contain("Backend Developer");
        sesionCreada.SystemPrompt.Should().Contain("Java");
        sesionCreada.SystemPrompt.Should().Contain("Spring");
        sesionCreada.SystemPrompt.Should().Contain("PREGUNTAS CRUZADAS"); // ≥2 techs
        _qdrant.Verify(q => q.SearchAsync(It.IsAny<QdrantSearchRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _reranker.Verify(r => r.RerankAsync(It.IsAny<string>(), It.IsAny<List<QdrantSearchResult>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Configure_OpenerVacio_DebeFallarYNoPersistir()
    {
        var (profile, techs) = BuildProfileAndTechs();
        _profiles.Setup(p => p.LoadForInterviewAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<int>>()))
            .ReturnsAsync((profile, techs, null));
        _reranker.SetupGet(r => r.Enabled).Returns(false);
        _qdrant.Setup(q => q.SearchAsync(It.IsAny<QdrantSearchRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildQdrantResults(10));
        _reranker.Setup(r => r.RerankAsync(It.IsAny<string>(), It.IsAny<List<QdrantSearchResult>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, List<QdrantSearchResult> cands, int k, CancellationToken _) => cands.Take(k).ToList());
        _behavioral.Setup(b => b.GetRandomQuestionsAsync(It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync(new List<BehavioralQuestionContext>());

        _store.Setup(s => s.CreateWithTechnologiesAsync(It.IsAny<InterviewSession>(), It.IsAny<IEnumerable<int>>()))
            .ReturnsAsync((InterviewSession s, IEnumerable<int> _) => s);

        // El cliente LLM devuelve respuesta vacía → Configure debe fallar
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "", Error = "timeout" });

        var service = BuildService();

        var result = await service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
        {
            ProfileId = 10, Level = "Mid", SelectedTechnologyIds = new() { 100 }
        }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("servicio de IA");
    }

    [Fact]
    public async Task Configure_QdrantFalla_DebeContinuarSinContextoTecnico()
    {
        // Resiliencia documentada: si Qdrant cae, la entrevista NO se rompe; sólo
        // pierde el contexto técnico. Behavioral y opener siguen funcionando.
        var (profile, techs) = BuildProfileAndTechs();
        _profiles.Setup(p => p.LoadForInterviewAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<int>>()))
            .ReturnsAsync((profile, techs, null));
        _reranker.SetupGet(r => r.Enabled).Returns(true);

        _qdrant.Setup(q => q.SearchAsync(It.IsAny<QdrantSearchRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Qdrant no responde"));

        _behavioral.Setup(b => b.GetRandomQuestionsAsync(5, "Mid"))
            .ReturnsAsync(BuildBehavioralResults(5));

        _store.Setup(s => s.CreateWithTechnologiesAsync(It.IsAny<InterviewSession>(), It.IsAny<IEnumerable<int>>()))
            .ReturnsAsync((InterviewSession s, IEnumerable<int> _) => s);

        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "Bienvenido." });

        var service = BuildService();
        var result = await service.ConfigureInterviewAsync(new ConfigureInterviewRequestDto
        {
            ProfileId = 10, Level = "Mid", SelectedTechnologyIds = new() { 100 }
        }, Guid.NewGuid());

        result.Success.Should().BeTrue();
    }

    // ══════════════════════════════════════════════════════════
    //  SendMessageAsync — schedule de turnos
    // ══════════════════════════════════════════════════════════

    private static InterviewSession BuildSession(Guid? userId = null, string estado = "EnCurso")
    {
        var contextoBeh = new
        {
            tecnico = Array.Empty<object>(),
            documentos = Array.Empty<object>(),
            behavioral = new[]
            {
                new { questionText = "Háblame de un conflicto de equipo (T2)", category = "Liderazgo", competency = "Conflicto",   difficulty = "Mid", evaluationCriteria = new string[0], redFlags = new string[0] },
                new { questionText = "Háblame de un fracaso (T3)",            category = "Liderazgo", competency = "Resiliencia", difficulty = "Mid", evaluationCriteria = new string[0], redFlags = new string[0] },
                new { questionText = "Háblame de un éxito (T4)",              category = "Liderazgo", competency = "Logros",      difficulty = "Mid", evaluationCriteria = new string[0], redFlags = new string[0] },
                new { questionText = "Háblame de feedback (T5)",              category = "Liderazgo", competency = "Feedback",    difficulty = "Mid", evaluationCriteria = new string[0], redFlags = new string[0] },
                new { questionText = "Háblame de mentoring (T6)",             category = "Liderazgo", competency = "Mentoring",   difficulty = "Mid", evaluationCriteria = new string[0], redFlags = new string[0] }
            }
        };
        return new InterviewSession
        {
            Id = Guid.NewGuid(),
            UsuarioId = userId ?? Guid.NewGuid(),
            TipoEntrevista = "mixta",
            Tecnologia = "Java",
            Nivel = "Mid",
            Estado = estado,
            SystemPrompt = "PROMPT BASE DE LA ENTREVISTA",
            ContextoRecuperado = JsonSerializer.Serialize(contextoBeh, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }),
            FechaInicio = DateTime.UtcNow,
            DuracionMinutos = 60
        };
    }

    private static List<InterviewMessage> BuildHistory(Guid sessionId, int entrevistadorTurns)
    {
        // Devuelve [system, opener, (cand+entr) * (entrevistadorTurns - 1)]
        // El "siguiente turno" del entrevistador será entrevistadorTurns + 1
        var msgs = new List<InterviewMessage>
        {
            new() { SessionId = sessionId, Rol = "system", Contenido = "PROMPT", Orden = 0, FechaCreacion = DateTime.UtcNow }
        };
        if (entrevistadorTurns >= 1)
            msgs.Add(new InterviewMessage { SessionId = sessionId, Rol = "entrevistador", Contenido = "Hola", Orden = 1, FechaCreacion = DateTime.UtcNow });
        int orden = 2;
        for (int i = 1; i < entrevistadorTurns; i++)
        {
            msgs.Add(new InterviewMessage { SessionId = sessionId, Rol = "candidato",     Contenido = $"resp {i}",  Orden = orden++, FechaCreacion = DateTime.UtcNow });
            msgs.Add(new InterviewMessage { SessionId = sessionId, Rol = "entrevistador", Contenido = $"preg {i}",  Orden = orden++, FechaCreacion = DateTime.UtcNow });
        }
        return msgs;
    }

    [Fact]
    public async Task Send_SesionInexistente_DebeFallar()
    {
        _store.Setup(s => s.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((InterviewSession?)null);
        var service = BuildService();

        var result = await service.SendMessageAsync(Guid.NewGuid(),
            new SendMessageRequestDto { Mensaje = "Hola" }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("no encontrada");
    }

    [Fact]
    public async Task Send_OtroUsuario_DebeFallar()
    {
        var sesion = BuildSession(Guid.NewGuid());
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        var service = BuildService();

        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Hola" }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("acceso");
    }

    [Fact]
    public async Task Send_SesionFinalizada_DebeFallar()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId, estado: "Finalizada");
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        var service = BuildService();

        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Hola" }, userId);

        result.Success.Should().BeFalse();
    }

    [Fact]
    public async Task Send_MensajeVacio_DebeFallar()
    {
        var service = BuildService();
        var result = await service.SendMessageAsync(Guid.NewGuid(),
            new SendMessageRequestDto { Mensaje = "  " }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("vacío");
    }

    [Fact]
    public async Task Send_TurnoT2_DebeInyectarInstruccionConductual()
    {
        // Turno 2 del entrevistador → debe inyectar el primer behavioral.
        // Historial: system + opener (entrevistador #1) → próximo entrevistador será #2.
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);

        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        ChatRequest? capturedReq = null;
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => capturedReq = r)
            .ReturnsAsync(new ChatResult { Content = "Cuéntame de una vez que tuviste un conflicto." });

        var service = BuildService();
        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Soy Roberto" }, userId);

        result.Success.Should().BeTrue();
        capturedReq.Should().NotBeNull();
        var system = string.Concat(capturedReq!.Messages.Where(m => m.Role == "system").Select(m => m.Content));
        system.Should().Contain("INSTRUCCIÓN PRIORITARIA");
        system.Should().Contain("conductual");
        system.Should().Contain("Conflicto"); // competencia del primer behavioral
    }

    [Fact]
    public async Task Send_TurnoT7_DebeInyectarInstruccionTecnica()
    {
        // Próximo entrevistador = 7 → necesitamos historial con 6 entrevistadorTurns
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 6);

        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        ChatRequest? capturedReq = null;
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => capturedReq = r)
            .ReturnsAsync(new ChatResult { Content = "¿Qué patrón de diseño usarías para X?" });

        var service = BuildService();
        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "respondí lo conductual" }, userId);

        result.Success.Should().BeTrue();
        var system = string.Concat(capturedReq!.Messages.Where(m => m.Role == "system").Select(m => m.Content));
        system.Should().Contain("INSTRUCCIÓN PRIORITARIA");
        system.Should().Contain("TÉCNICO");
        system.Should().NotContain("conductual\nEs"); // no mezcla con conductual
    }

    [Fact]
    public async Task Send_TurnoT14_DebeInyectarInstruccionDeCierre()
    {
        // Próximo entrevistador = 14 → historial con 13 entrevistadorTurns.
        // T14 es el cierre obligatorio tras: T1 opener + T2-T6 conductual +
        // T7-T11 técnico + T12-T13 preguntas del candidato (FASE 4 nueva).
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 13);

        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        ChatRequest? capturedReq = null;
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => capturedReq = r)
            .ReturnsAsync(new ChatResult { Content = "Gracias por tu tiempo. [FIN_ENTREVISTA]" });

        var service = BuildService();
        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "última respuesta" }, userId);

        result.Success.Should().BeTrue();
        result.Data!.EntrevistaFinalizada.Should().BeTrue();
        result.Data.Contenido.Should().NotContain("[FIN_ENTREVISTA]"); // marcador removido
        var system = string.Concat(capturedReq!.Messages.Where(m => m.Role == "system").Select(m => m.Content));
        system.Should().Contain("TERMINA en este turno");
        system.Should().Contain("FIN_ENTREVISTA");
    }

    [Theory]
    [InlineData("Gracias. **FIN_ENTREVISTA**")]
    [InlineData("Eso es todo. (Fin Entrevista)")]
    [InlineData("Despedida. [Fin_Entrevista]")]
    [InlineData("Adiós. \"FIN_ENTREVISTA\"")]
    [InlineData("Final. fin entrevista")]
    public async Task Send_DetectaMarcadoresDeFinEnVariantes(string respuestaLLM)
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = respuestaLLM });
        var service = BuildService();

        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "x" }, userId);

        result.Success.Should().BeTrue();
        result.Data!.EntrevistaFinalizada.Should().BeTrue();
    }

    [Fact]
    public async Task Send_DespedidaSinMarcador_DebeAutoCerrar()
    {
        // Auto-marker LooksLikeFarewell: ≥2 señales de despedida + sin pregunta abierta.
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult
            {
                Content = "Muchas gracias por tu tiempo. Te deseo éxito en tu búsqueda."
            });
        var service = BuildService();

        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "x" }, userId);

        result.Success.Should().BeTrue();
        result.Data!.EntrevistaFinalizada.Should().BeTrue();
    }

    [Fact]
    public async Task Send_DespedidaConPreguntaAbierta_NoDebeCerrar()
    {
        // Falso positivo evitado: aunque hay señales de despedida, si termina con
        // pregunta abierta NO se cierra (el LLM podría estar haciendo una pausa cortés).
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult
            {
                Content = "Muchas gracias por tu tiempo. ¿Tienes alguna pregunta para mí?"
            });
        var service = BuildService();

        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "x" }, userId);

        result.Success.Should().BeTrue();
        result.Data!.EntrevistaFinalizada.Should().BeFalse();
    }

    [Fact]
    public async Task Send_RetryEscalonado_TodosFallan_DebeBorrarMensajeYDevolverError()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        // Los 3 intentos devuelven contenido vacío
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "", Error = "timeout" });

        var service = BuildService();
        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Hola" }, userId);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("reenvía");
        _chat.Verify(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        // Mensaje del candidato eliminado para permitir retry limpio sin duplicar
        _store.Verify(s => s.DeleteMessageByOrdenAsync(sesion.Id, It.IsAny<int>()), Times.Once);
    }

    [Fact]
    public async Task Send_RetryEscalonado_SegundoIntentoExitoso_DebeContinuar()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var llamadas = 0;
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                llamadas++;
                return llamadas == 1
                    ? new ChatResult { Content = "" }
                    : new ChatResult { Content = "Recuperado." };
            });

        var service = BuildService();
        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Hola" }, userId);

        result.Success.Should().BeTrue();
        result.Data!.Contenido.Should().Be("Recuperado.");
        llamadas.Should().Be(2);
        _store.Verify(s => s.DeleteMessageByOrdenAsync(sesion.Id, It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task Send_InstruccionDelTurno_VaAparteYElPromptBaseQuedaIntacto()
    {
        // Para que Anthropic lea el prompt base de la caché, ese primer system tiene que
        // ser idéntico en todos los turnos: la instrucción del turno va en uno posterior.
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        ChatRequest? capturedReq = null;
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => capturedReq = r)
            .ReturnsAsync(new ChatResult { Content = "Cuéntame de una vez que tuviste un conflicto." });

        var result = await BuildService().SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Soy Roberto" }, userId);

        result.Success.Should().BeTrue();
        var sistemas = capturedReq!.Messages.Where(m => m.Role == "system").ToList();
        sistemas.Should().HaveCount(2);
        sistemas[0].Content.Should().Be("PROMPT BASE DE LA ENTREVISTA");
        sistemas[1].Content.Should().StartWith("\n\n=== INSTRUCCIÓN PRIORITARIA");
        capturedReq.Messages.Take(2).Should().OnlyContain(m => m.Role == "system");
    }

    [Fact]
    public async Task Send_SegundoIntento_QuitaSoloLaInstruccionDelTurno()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var pedidos = new List<ChatRequest>();
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => pedidos.Add(r))
            .ReturnsAsync(() => pedidos.Count < 2
                ? new ChatResult { Content = "", Error = "timeout" }
                : new ChatResult { Content = "Sigamos." });

        var result = await BuildService().SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Soy Roberto" }, userId);

        result.Success.Should().BeTrue();
        pedidos.Should().HaveCount(2);
        var sistemas = pedidos[1].Messages.Where(m => m.Role == "system").ToList();
        sistemas.Should().ContainSingle().Which.Content.Should().Be("PROMPT BASE DE LA ENTREVISTA");
        pedidos[1].Messages.Count(m => m.Role != "system")
            .Should().Be(pedidos[0].Messages.Count(m => m.Role != "system"));
    }

    [Fact]
    public async Task Send_TercerIntentoConClaude_NoRecortaElHistorial()
    {
        // Con 1M tokens de contexto recortar no rescata nada: solo haría que el
        // entrevistador olvidara la conversación.
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 6);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var pedidos = new List<ChatRequest>();
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => pedidos.Add(r))
            .ReturnsAsync(() => pedidos.Count < 3
                ? new ChatResult { Content = "", Error = "timeout" }
                : new ChatResult { Content = "Sigamos." });

        var result = await BuildService().SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Mi respuesta" }, userId);

        result.Success.Should().BeTrue();
        pedidos.Should().HaveCount(3);
        var conversacionCompleta = pedidos[0].Messages.Count(m => m.Role != "system");
        conversacionCompleta.Should().BeGreaterThan(6);
        pedidos[2].Messages.Count(m => m.Role != "system").Should().Be(conversacionCompleta);
        pedidos[2].Messages.Should().BeEquivalentTo(pedidos[0].Messages, o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task Send_TercerIntentoConModeloLocal_RecortaPeroConservaPromptEInstruccion()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 6);
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var pedidos = new List<ChatRequest>();
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => pedidos.Add(r))
            .ReturnsAsync(() => pedidos.Count < 3
                ? new ChatResult { Content = "", Error = "timeout" }
                : new ChatResult { Content = "Sigamos." });

        var result = await BuildService(new() { ["Llm:Provider"] = "ollama" }).SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "Mi respuesta" }, userId);

        result.Success.Should().BeTrue();
        pedidos.Should().HaveCount(3);
        pedidos[2].Messages.Count(m => m.Role != "system").Should().Be(6);
        var sistema = string.Concat(pedidos[2].Messages.Where(m => m.Role == "system").Select(m => m.Content));
        sistema.Should().StartWith("PROMPT BASE DE LA ENTREVISTA");
        sistema.Should().Contain("INSTRUCCIÓN PRIORITARIA");
    }

    [Fact]
    public async Task Send_MensajeDemasiadoLargo_DebeFallarSinLlamarAlLlmNiGuardar()
    {
        var userId = Guid.NewGuid();
        var service = BuildService(new() { ["Interview:MaxCaracteresPorMensaje"] = "100" });

        var result = await service.SendMessageAsync(Guid.NewGuid(),
            new SendMessageRequestDto { Mensaje = new string('a', 101) }, userId);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("demasiado largo").And.Contain("100");
        _chat.Verify(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        _store.Verify(s => s.AddMessageAsync(It.IsAny<Guid>(), It.IsAny<InterviewMessage>()), Times.Never);
    }

    [Fact]
    public async Task Send_MensajeJustoEnElLimite_NoSeRechazaPorLargo()
    {
        var service = BuildService(new() { ["Interview:MaxCaracteresPorMensaje"] = "100" });

        // La sesión no existe: debe fallar por eso, no por el largo
        var result = await service.SendMessageAsync(Guid.NewGuid(),
            new SendMessageRequestDto { Mensaje = new string('a', 100) }, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.Message.Should().NotContain("demasiado largo");
    }

    // ── Conducta inapropiada ────────────────────────────────

    // Historial con `entrevistadorTurns` turnos del entrevistador; los primeros
    // mensajes del candidato se reemplazan por `candidatos` en orden.
    private List<InterviewMessage> HistorialConCandidatos(InterviewSession sesion, int entrevistadorTurns, params string[] candidatos)
    {
        var historial = BuildHistory(sesion.Id, entrevistadorTurns);
        var mensajesCandidato = historial.Where(m => m.Rol == "candidato").OrderBy(m => m.Orden).ToList();
        for (int i = 0; i < candidatos.Length; i++)
            mensajesCandidato[i].Contenido = candidatos[i];
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        return historial;
    }

    private async Task<string> SystemEnviado(InterviewSession sesion, string mensaje)
    {
        ChatRequest? capturedReq = null;
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChatRequest, CancellationToken>((r, _) => capturedReq = r)
            .ReturnsAsync(new ChatResult { Content = "Sigamos con la entrevista." });

        var result = await BuildService().SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = mensaje }, sesion.UsuarioId);

        result.Success.Should().BeTrue();
        return string.Concat(capturedReq!.Messages.Where(m => m.Role == "system").Select(m => m.Content));
    }

    [Fact]
    public async Task Send_StrikeAnteriorYMensajeLimpio_VuelveAlPlanDeTurnos()
    {
        // Antes un solo strike en el historial dejaba TODOS los turnos siguientes con la
        // instrucción de conducta: nunca llegaban las conductuales, técnicas ni el cierre.
        // Strike en la respuesta al opener: el T2 fue de conducta y no consume la
        // primera conductual, que se pide ahora.
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 2, "el pinche servidor se caía cada noche");

        var system = await SystemEnviado(sesion, "Aprendí a pedir ayuda a tiempo y a documentar el problema.");

        system.Should().NotContain("INAPROPIADO");
        system.Should().Contain("conductual");
        system.Should().Contain("Conflicto"); // conductual #0
    }

    [Fact]
    public async Task Send_StrikeEnRespuestaAConductual_NoSeSaltaLaSiguiente()
    {
        // T2 pidió la conductual #0; la respuesta fue inapropiada y el T3 la repitió.
        // Tras la respuesta limpia toca la #1, no la #2.
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 3,
            "Hola, soy desarrollador backend.", "el pinche servidor se caía cada noche");

        var system = await SystemEnviado(sesion, "Discutimos, escuché su postura y acordamos una prueba.");

        system.Should().NotContain("INAPROPIADO");
        system.Should().Contain("Resiliencia"); // conductual #1
        system.Should().NotContain("Logros");   // la #2 todavía no
    }

    [Fact]
    public async Task Send_MensajeActualInapropiado_AplicaLaEtapaDelTotalAcumulado()
    {
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 2, "el pinche servidor se caía cada noche");

        var system = await SystemEnviado(sesion, "qué pinche pregunta");

        system.Should().Contain("volvió a ser INAPROPIADO (2ª vez");
        system.Should().NotContain("Resiliencia");
    }

    [Fact]
    public async Task Send_TercerMensajeInapropiado_PideCerrarLaEntrevista()
    {
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 3, "pinche pregunta", "vete a la mierda");

        var system = await SystemEnviado(sesion, "chinga tu madre");

        system.Should().Contain("INAPROPIADO por 3ª vez");
        system.Should().Contain("FIN_ENTREVISTA");
    }

    [Fact]
    public async Task Send_TresStrikesAcumuladosYMensajeLimpio_NoCierraLaEntrevista()
    {
        // Antes, con 3 strikes en el historial, un mensaje limpio recibía "CIERRA la
        // entrevista AHORA".
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 4, "pinche pregunta", "vete a la mierda", "eres un pendejo");

        var system = await SystemEnviado(sesion, "Perdón, me dejé llevar. Sigamos, por favor.");

        system.Should().NotContain("INAPROPIADO");
        system.Should().NotContain("CIERRA la entrevista AHORA");
        system.Should().Contain("Conflicto"); // el plan sigue donde se quedó
    }

    [Fact]
    public async Task Send_ReenvioDeMensajeSinRespuesta_NoCuentaComoRepeticion()
    {
        // Tras un tiempo agotado el mensaje queda guardado sin respuesta; si el candidato
        // lo vuelve a mandar idéntico no es spam.
        const string largo = "Trabajé tres años como desarrollador backend usando .NET y SQL Server";
        var sesion = BuildSession();
        var historial = BuildHistory(sesion.Id, entrevistadorTurns: 1);
        historial.Add(new InterviewMessage
        {
            SessionId = sesion.Id, Rol = "candidato", Contenido = largo, Orden = 2, FechaCreacion = DateTime.UtcNow
        });
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var system = await SystemEnviado(sesion, largo);

        system.Should().NotContain("INAPROPIADO");
    }

    [Fact]
    public async Task Send_MensajeLargoRepetidoTrasRespuesta_SiCuentaComoRepeticion()
    {
        const string largo = "Trabajé tres años como desarrollador backend usando .NET y SQL Server";
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 2, largo);

        var system = await SystemEnviado(sesion, largo);

        system.Should().Contain("INAPROPIADO (1ª vez");
    }

    [Fact]
    public async Task Send_RespuestaCortaRepetida_NoCuentaComoStrike()
    {
        var sesion = BuildSession();
        HistorialConCandidatos(sesion, entrevistadorTurns: 2, "Sí.");

        var system = await SystemEnviado(sesion, "Sí.");

        system.Should().NotContain("INAPROPIADO");
        system.Should().Contain("Resiliencia");
    }

    [Fact]
    public async Task Send_LimiteDeMensajesAlcanzado_DebeFallar()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        // 50 mensajes ya en historial → MaxMensajesPorSesion=50 → bloqueado
        var msgs = new List<InterviewMessage>();
        for (int i = 0; i < 50; i++)
            msgs.Add(new InterviewMessage { SessionId = sesion.Id, Rol = "candidato", Contenido = $"m{i}", Orden = i, FechaCreacion = DateTime.UtcNow });

        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(msgs);
        var service = BuildService();

        var result = await service.SendMessageAsync(sesion.Id,
            new SendMessageRequestDto { Mensaje = "uno más" }, userId);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("límite");
    }

    // ══════════════════════════════════════════════════════════
    //  EndInterviewAsync
    // ══════════════════════════════════════════════════════════

    [Fact]
    public async Task End_SesionInexistente_DebeFallar()
    {
        _store.Setup(s => s.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((InterviewSession?)null);
        var service = BuildService();

        var result = await service.EndInterviewAsync(Guid.NewGuid(), Guid.NewGuid());

        result.Success.Should().BeFalse();
    }

    [Fact]
    public async Task End_SinRespuestasDelCandidato_DebeFallar()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = new List<InterviewMessage>
        {
            new() { SessionId = sesion.Id, Rol = "system", Contenido = "p", Orden = 0, FechaCreacion = DateTime.UtcNow },
            new() { SessionId = sesion.Id, Rol = "entrevistador", Contenido = "Hola", Orden = 1, FechaCreacion = DateTime.UtcNow }
        };
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        var service = BuildService();

        var result = await service.EndInterviewAsync(sesion.Id, userId);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("respuestas");
    }

    [Fact]
    public async Task End_SesionYaFinalizada_DebeRetornarEvaluacionExistenteSinLlamarLLM()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId, estado: "Finalizada");
        sesion.EvaluacionJson = JsonSerializer.Serialize(new InterviewEvaluationDto
        {
            PuntuacionGeneral = 87, NivelEvaluado = "Mid",
            Recomendacion = "Apto", ResumenGeneral = "Buen desempeño"
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        var service = BuildService();

        var result = await service.EndInterviewAsync(sesion.Id, userId);

        result.Success.Should().BeTrue();
        result.Data!.PuntuacionGeneral.Should().Be(87);
        result.Data.Recomendacion.Should().Be("Apto");
        _chat.Verify(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task End_FlujoFeliz_DebeParsearJsonYActualizarSesion()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = new List<InterviewMessage>
        {
            new() { SessionId = sesion.Id, Rol = "entrevistador", Contenido = "¿Qué es OOP?", Orden = 1, FechaCreacion = DateTime.UtcNow },
            new() { SessionId = sesion.Id, Rol = "candidato",     Contenido = "Es un paradigma...", Orden = 2, FechaCreacion = DateTime.UtcNow }
        };
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var jsonValido = """
            {
              "puntuacionGeneral": 75,
              "nivelEvaluado": "Mid",
              "competencias": [{"nombre":"OOP","puntuacion":4,"justificacion":"sólido"}],
              "resumenGeneral": "Buen candidato",
              "fortalezas": ["claridad"],
              "areasDeMejora": ["profundizar en patrones"],
              "recomendacion": "Apto"
            }
            """;
        _chat.Setup(c => c.ChatAsync(It.Is<ChatRequest>(r => r.Stage == "evaluation"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = jsonValido });

        var service = BuildService();
        var result = await service.EndInterviewAsync(sesion.Id, userId);

        result.Success.Should().BeTrue();
        result.Data!.PuntuacionGeneral.Should().Be(75);
        result.Data.Recomendacion.Should().Be("Apto");
        sesion.Estado.Should().Be("Finalizada");
        sesion.FechaFin.Should().NotBeNull();
        sesion.EvaluacionJson.Should().NotBeNull();
    }

    [Fact]
    public async Task End_JsonInvalidoTrasRetries_DebeUsarFallback()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = new List<InterviewMessage>
        {
            new() { SessionId = sesion.Id, Rol = "candidato", Contenido = "respuesta", Orden = 1, FechaCreacion = DateTime.UtcNow }
        };
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = "esto no es JSON parseable" });

        var service = BuildService();
        var result = await service.EndInterviewAsync(sesion.Id, userId);

        result.Success.Should().BeTrue();
        result.Data!.PuntuacionGeneral.Should().Be(0);
        result.Data.Recomendacion.Should().Be("Con reservas");
        _chat.Verify(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task End_JsonEnvueltoEnMarkdown_DebeExtraerYParsear()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = new List<InterviewMessage>
        {
            new() { SessionId = sesion.Id, Rol = "candidato", Contenido = "respuesta", Orden = 1, FechaCreacion = DateTime.UtcNow }
        };
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);

        var json = "Aquí tienes la evaluación:\n```json\n" +
                   "{\"puntuacionGeneral\":50,\"nivelEvaluado\":\"Mid\",\"recomendacion\":\"Con reservas\",\"resumenGeneral\":\"x\"}" +
                   "\n```";
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResult { Content = json });

        var service = BuildService();
        var result = await service.EndInterviewAsync(sesion.Id, userId);

        result.Success.Should().BeTrue();
        result.Data!.PuntuacionGeneral.Should().Be(50);
    }

    [Fact]
    public async Task End_LlmTiraExcepcion3Veces_DebeFallar()
    {
        var userId = Guid.NewGuid();
        var sesion = BuildSession(userId);
        var historial = new List<InterviewMessage>
        {
            new() { SessionId = sesion.Id, Rol = "candidato", Contenido = "respuesta", Orden = 1, FechaCreacion = DateTime.UtcNow }
        };
        _store.Setup(s => s.GetByIdAsync(sesion.Id)).ReturnsAsync(sesion);
        _store.Setup(s => s.GetMessagesAsync(sesion.Id)).ReturnsAsync(historial);
        _chat.Setup(c => c.ChatAsync(It.IsAny<ChatRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("LLM down"));

        var service = BuildService();
        var result = await service.EndInterviewAsync(sesion.Id, userId);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("servicio de IA");
    }
}
