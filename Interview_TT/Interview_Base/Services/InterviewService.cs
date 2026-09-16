using System.Text.Json;
using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Interview;
using Interview_Base.DTOs.User;
using Interview_Base.Extensions;
using Interview_Base.Models;
using Interview_Base.Models.Interview;
using Interview_Base.Services.Interfaces;
using InterviewSimulator.Voz.Core.Interfaces;
using InterviewSimulator.Voz.Core.Modelos;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SharedContracts.Events;

namespace Interview_Base.Services;

public class InterviewService : IInterviewService
{
    private readonly IChatClient _chat;
    private readonly IQdrantSearchClient _qdrant;
    private readonly IBehavioralQuestionProvider _behavioral;
    private readonly IInterviewSessionStore _store;
    private readonly IAuditService _audit;
    private readonly IProfileService _profiles;
    private readonly IChunkReranker _reranker;
    private readonly IMisconductDetector _misconduct;
    private readonly IPublishEndpoint _publish;
    private readonly ICatalogoVoces _catalogoVoces;
    private readonly IConfiguration _config;
    private readonly ILogger<InterviewService> _logger;

    private static readonly HashSet<string> TiposValidos = new(StringComparer.OrdinalIgnoreCase)
        { "tecnica", "behavioral", "mixta" };

    private static readonly HashSet<string> NivelesValidos = new(StringComparer.OrdinalIgnoreCase)
        { "Junior", "Mid", "Senior" };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public InterviewService(
        IChatClient chat,
        IQdrantSearchClient qdrant,
        IBehavioralQuestionProvider behavioral,
        IInterviewSessionStore store,
        IAuditService audit,
        IProfileService profiles,
        IChunkReranker reranker,
        IMisconductDetector misconduct,
        IPublishEndpoint publish,
        ICatalogoVoces catalogoVoces,
        IConfiguration config,
        ILogger<InterviewService> logger)
    {
        _chat = chat;
        _qdrant = qdrant;
        _behavioral = behavioral;
        _store = store;
        _audit = audit;
        _profiles = profiles;
        _reranker = reranker;
        _misconduct = misconduct;
        _publish = publish;
        _catalogoVoces = catalogoVoces;
        _config = config;
        _logger = logger;
    }

    // Helper: publica un evento sin tirar la petición si el bus falla.
    private async Task PublishSafeAsync<T>(T evt, string name) where T : class
    {
        try
        {
            await _publish.Publish(evt);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo publicar evento {Evento} al broker", name);
        }
    }

    // ── StartInterviewAsync ─────────────────────────────────

    public async Task<ApiResponseDto<InterviewSessionDto>> StartInterviewAsync(
        StartInterviewRequestDto request, Guid userId)
    {
        // Validar request
        var errors = ValidateStartRequest(request);
        if (errors.Count > 0)
            return ApiResponseDto<InterviewSessionDto>.Fail(errors);

        var tipo = request.TipoEntrevista.ToLowerInvariant();
        var nivel = NivelesValidos.First(n => n.Equals(request.Nivel, StringComparison.OrdinalIgnoreCase));

        // Recuperar contexto según tipo
        var contextoTecnico = new List<QdrantSearchResult>();
        var documentosTecnicos = new List<QdrantSearchResult>();
        var contextoBehavioral = new List<BehavioralQuestionContext>();

        var preguntasTecnicasCount = int.TryParse(_config["Interview:PreguntasTecnicasCount"], out var tc) ? tc : 10;
        var documentosTecnicosCount = int.TryParse(_config["Interview:DocumentosTecnicosCount"], out var dc) ? dc : 5;
        var preguntasBehavioralCount = int.TryParse(_config["Interview:PreguntasBehavioralCount"], out var bc) ? bc : 5;

        if (tipo is "tecnica" or "mixta")
        {
            try
            {
                // Preguntas técnicas
                contextoTecnico = await _qdrant.SearchAsync(new QdrantSearchRequest
                {
                    Category = "Technical",
                    DifficultyLevel = nivel,
                    Technology = request.Tecnologia,
                    Limit = preguntasTecnicasCount
                });

                // Documentos técnicos (material de referencia — sin filtro de categoría
                // para capturar chunks de documentación que tienen categorías variadas)
                var docsCandidatos = await _qdrant.SearchAsync(new QdrantSearchRequest
                {
                    Technology = request.Tecnologia,
                    Limit = documentosTecnicosCount + preguntasTecnicasCount
                });

                // Excluir los que ya están en contextoTecnico (por texto)
                var textosUsados = new HashSet<string>(contextoTecnico.Select(q => q.Text));
                documentosTecnicos = docsCandidatos
                    .Where(d => !textosUsados.Contains(d.Text))
                    .Take(documentosTecnicosCount)
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo conectar a Qdrant, continuando sin contexto técnico");
            }
        }

        if (tipo is "behavioral" or "mixta")
        {
            try
            {
                contextoBehavioral = await _behavioral.GetRandomQuestionsAsync(
                    preguntasBehavioralCount, nivel);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo obtener preguntas behavioral, continuando sin contexto behavioral");
            }
        }

        // Persona del entrevistador: se sortea ANTES del prompt para poder
        // imponerle el nombre al modelo, en vez de deducirlo despues de que se
        // presente. Asi la voz y el nombre no pueden desalinearse.
        var persona = _catalogoVoces.SortearPersona();

        // Construir system prompt
        var systemPrompt = BuildSystemPrompt(tipo, request.Tecnologia, nivel,
            contextoTecnico, documentosTecnicos, contextoBehavioral, persona);

        // Crear sesión
        var session = new InterviewSession
        {
            Id = Guid.NewGuid(),
            UsuarioId = userId,
            TipoEntrevista = tipo,
            Tecnologia = request.Tecnologia,
            Nivel = nivel,
            Estado = "EnCurso",
            SystemPrompt = systemPrompt,
            EntrevistadorNombre = persona.Nombre,
            EntrevistadorGenero = persona.Genero.ToString(),
            VozSid = persona.VozSid,
            ContextoRecuperado = SerializeContext(contextoTecnico, documentosTecnicos, contextoBehavioral),
            FechaInicio = DateTime.UtcNow,
            DuracionMinutos = Math.Min(request.DuracionMinutos,
                int.TryParse(_config["Interview:MaxDuracionMinutos"], out var max) ? max : 60)
        };

        await _store.CreateAsync(session);

        // Persistir system prompt como primer mensaje
        await _store.AddMessageAsync(session.Id, new InterviewMessage
        {
            Rol = "system",
            Contenido = systemPrompt,
            Orden = 0,
            FechaCreacion = DateTime.UtcNow
        });

        // Llamar al chat client para obtener mensaje inicial del entrevistador.
        // El kickoff "user" message es necesario para que el LLM no se vaya en modo
        // asistente genérico. NO se persiste — solo orienta la primera generación.
        string respuestaEntrevistador;
        try
        {
            var openerResult = await _chat.ChatAsync(new ChatRequest
            {
                Messages = new List<ChatMessage>
                {
                    new() { Role = "system", Content = systemPrompt },
                    new() { Role = "user", Content = "Hola, estoy listo/a para empezar la entrevista." }
                },
                SessionId = session.Id,
                Stage = "opener"
            });
            respuestaEntrevistador = openerResult.Content;
            if (string.IsNullOrWhiteSpace(respuestaEntrevistador))
                throw new InvalidOperationException(openerResult.Error ?? "Respuesta vacía");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al obtener mensaje inicial del entrevistador");
            return ApiResponseDto<InterviewSessionDto>.Fail(
                "No se pudo conectar con el servicio de IA. Intente nuevamente en unos segundos.");
        }

        // Persistir respuesta del entrevistador
        await _store.AddMessageAsync(session.Id, new InterviewMessage
        {
            Rol = "entrevistador",
            Contenido = respuestaEntrevistador,
            Orden = 1,
            FechaCreacion = DateTime.UtcNow
        });

        await _audit.LogAsync(userId, "INTERVIEW_START", "InterviewSessions",
            session.Id.ToString());

        await PublishSafeAsync(new EntrevistaIniciada
        {
            SessionId = session.Id,
            UserId = userId,
            Tipo = session.TipoEntrevista,
            Tecnologia = session.Tecnologia ?? string.Empty,
            Nivel = session.Nivel,
            Timestamp = DateTime.UtcNow
        }, nameof(EntrevistaIniciada));

        return ApiResponseDto<InterviewSessionDto>.Ok(MapToSessionDto(session, new List<InterviewMessage>
        {
            new() { Rol = "entrevistador", Contenido = respuestaEntrevistador, FechaCreacion = DateTime.UtcNow }
        }), "Entrevista iniciada exitosamente");
    }

    // ── ConfigureInterviewAsync (Fase 2 — multi-tech por perfil) ─────

    public async Task<ApiResponseDto<InterviewSessionDto>> ConfigureInterviewAsync(
        ConfigureInterviewRequestDto request, Guid userId)
    {
        // 1) Validaciones locales
        if (!NivelesValidos.Contains(request.Level))
            return ApiResponseDto<InterviewSessionDto>.Fail(
                "El nivel debe ser 'Junior', 'Mid' o 'Senior'.");

        var tipo = (request.TipoEntrevista ?? "mixta").ToLowerInvariant();
        if (!TiposValidos.Contains(tipo))
            return ApiResponseDto<InterviewSessionDto>.Fail(
                "El tipo de entrevista debe ser 'tecnica', 'behavioral' o 'mixta'.");

        var nivel = NivelesValidos.First(n => n.Equals(request.Level, StringComparison.OrdinalIgnoreCase));

        // 2) Validar perfil + techs contra el catálogo
        var (profile, techs, error) = await _profiles.LoadForInterviewAsync(
            request.ProfileId, nivel, request.SelectedTechnologyIds);

        if (error is not null || profile is null)
            return ApiResponseDto<InterviewSessionDto>.Fail(error ?? "Perfil inválido.");

        var techNames = techs.Select(t => t.Name).ToList();

        // 3) Recuperar contexto
        var contextoTecnico = new List<QdrantSearchResult>();
        var documentosTecnicos = new List<QdrantSearchResult>();
        var contextoBehavioral = new List<BehavioralQuestionContext>();

        var preguntasTecnicasCount = int.TryParse(_config["Interview:PreguntasTecnicasCount"], out var tc) ? tc : 10;
        var documentosTecnicosCount = int.TryParse(_config["Interview:DocumentosTecnicosCount"], out var dc) ? dc : 5;
        var preguntasBehavioralCount = int.TryParse(_config["Interview:PreguntasBehavioralCount"], out var bc) ? bc : 5;

        if (tipo is "tecnica" or "mixta")
        {
            try
            {
                // Pool ampliado cuando el reranker está activo — pedimos más a Qdrant
                // para darle al LLM-as-reranker margen de selección.
                var poolMult = int.TryParse(_config["Interview:Reranking:PoolMultiplier"], out var pm) ? pm : 4;
                var qaPool  = _reranker.Enabled ? preguntasTecnicasCount * poolMult : preguntasTecnicasCount;
                var docPool = _reranker.Enabled
                    ? (documentosTecnicosCount + preguntasTecnicasCount) * poolMult
                    : (documentosTecnicosCount + preguntasTecnicasCount);

                var qaCandidates = await _qdrant.SearchAsync(new QdrantSearchRequest
                {
                    Category = "Technical",
                    DifficultyLevel = nivel,
                    Technologies = techNames,
                    Limit = qaPool
                });

                var docCandidates = await _qdrant.SearchAsync(new QdrantSearchRequest
                {
                    Technologies = techNames,
                    Limit = docPool
                });

                // Re-ranker: ordena los candidatos por relevancia al query sintético.
                // Si está deshabilitado o falla, degrada a "toma los primeros topK".
                var rerankQuery = $"Entrevista técnica para {profile.Name} nivel {nivel}. Stack: {string.Join(", ", techNames)}. Enfocar en preguntas y conceptos clave.";
                contextoTecnico = await _reranker.RerankAsync(
                    rerankQuery, qaCandidates, preguntasTecnicasCount);

                // Dedup doc candidates contra las preguntas antes de rerankearlos
                var usados = new HashSet<string>(contextoTecnico.Select(q => q.Text));
                var docFiltrados = docCandidates.Where(d => !usados.Contains(d.Text)).ToList();

                documentosTecnicos = await _reranker.RerankAsync(
                    rerankQuery, docFiltrados, documentosTecnicosCount);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo conectar a Qdrant; sin contexto técnico");
            }
        }

        if (tipo is "behavioral" or "mixta")
        {
            try
            {
                contextoBehavioral = await _behavioral.GetRandomQuestionsAsync(
                    preguntasBehavioralCount, nivel);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo obtener preguntas behavioral");
            }
        }

        // 3.5) Persona del entrevistador. Se sortea ANTES del prompt para
        // imponerle el nombre al modelo en vez de deducirlo de su presentacion.
        var persona = _catalogoVoces.SortearPersona();

        // 4) System prompt enriquecido con perfil + nivel + techs + instrucción cross-tech
        var systemPrompt = BuildSystemPromptForProfile(
            tipo, profile.Name, profile.Description, nivel, techNames,
            contextoTecnico, documentosTecnicos, contextoBehavioral, persona);

        // 5) Crear sesión + junction en transacción
        var session = new InterviewSession
        {
            Id = Guid.NewGuid(),
            UsuarioId = userId,
            TipoEntrevista = tipo,
            Tecnologia = techNames.FirstOrDefault(),        // snapshot legacy: primera tech
            Nivel = nivel,
            Estado = "EnCurso",
            SystemPrompt = systemPrompt,
            EntrevistadorNombre = persona.Nombre,
            EntrevistadorGenero = persona.Genero.ToString(),
            VozSid = persona.VozSid,
            ContextoRecuperado = SerializeContext(contextoTecnico, documentosTecnicos, contextoBehavioral),
            FechaInicio = DateTime.UtcNow,
            DuracionMinutos = Math.Min(request.DuracionMinutos,
                int.TryParse(_config["Interview:MaxDuracionMinutos"], out var max) ? max : 180),
            ITProfileId = profile.Id
        };

        await _store.CreateWithTechnologiesAsync(session, techs.Select(t => t.Id));

        // System prompt como primer mensaje
        await _store.AddMessageAsync(session.Id, new InterviewMessage
        {
            Rol = "system",
            Contenido = systemPrompt,
            Orden = 0,
            FechaCreacion = DateTime.UtcNow
        });

        // 6) Llamar al chat client para mensaje inicial.
        // El kickoff "user" message es necesario: sin él, el LLM a veces colapsa al
        // modo asistente genérico ("¿En qué puedo ayudarte?") en vez del rol entrevistadora.
        // Este mensaje NO se persiste — solo orienta al modelo en la primera generación.
        string respuestaEntrevistador;
        try
        {
            var openerResult = await _chat.ChatAsync(new ChatRequest
            {
                Messages = new List<ChatMessage>
                {
                    new() { Role = "system", Content = systemPrompt },
                    new() { Role = "user", Content = "Hola, estoy listo/a para empezar la entrevista." }
                },
                SessionId = session.Id,
                Stage = "opener"
            });
            respuestaEntrevistador = openerResult.Content;
            if (string.IsNullOrWhiteSpace(respuestaEntrevistador))
                throw new InvalidOperationException(openerResult.Error ?? "Respuesta vacía");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al obtener mensaje inicial en ConfigureInterview");
            return ApiResponseDto<InterviewSessionDto>.Fail(
                "No se pudo conectar con el servicio de IA. Intente nuevamente en unos segundos.");
        }

        await _store.AddMessageAsync(session.Id, new InterviewMessage
        {
            Rol = "entrevistador",
            Contenido = respuestaEntrevistador,
            Orden = 1,
            FechaCreacion = DateTime.UtcNow
        });

        await _audit.LogAsync(userId, "INTERVIEW_CONFIGURE", "InterviewSessions",
            session.Id.ToString());

        await PublishSafeAsync(new EntrevistaIniciada
        {
            SessionId = session.Id,
            UserId = userId,
            Tipo = session.TipoEntrevista,
            Tecnologia = string.Join(", ", techNames),
            Nivel = session.Nivel,
            Timestamp = DateTime.UtcNow
        }, nameof(EntrevistaIniciada));

        return ApiResponseDto<InterviewSessionDto>.Ok(
            MapToSessionDto(session, new List<InterviewMessage>
            {
                new() { Rol = "entrevistador", Contenido = respuestaEntrevistador, FechaCreacion = DateTime.UtcNow }
            }),
            $"Entrevista configurada para {profile.Name} ({nivel}) con {techNames.Count} tecnologías");
    }

    // ── SendMessageAsync ────────────────────────────────────

    public async Task<ApiResponseDto<InterviewMessageDto>> SendMessageAsync(
        Guid sessionId, SendMessageRequestDto request, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(request.Mensaje))
            return ApiResponseDto<InterviewMessageDto>.Fail("El mensaje no puede estar vacío.");

        // Tope de largo por mensaje. Sin él, pegar un documento enorme llegaba al LLM,
        // la API lo rechazaba por exceder el contexto y el candidato solo veía "tardó
        // demasiado". Un turno hablado no llega al tope: nginx corta el audio en 20 MB
        // (unos 10 minutos de voz, del orden de 10 mil caracteres transcritos).
        var maxCaracteres = int.TryParse(_config["Interview:MaxCaracteresPorMensaje"], out var mc) ? mc : 15000;
        if (request.Mensaje.Length > maxCaracteres)
            return ApiResponseDto<InterviewMessageDto>.Fail(
                $"Tu mensaje es demasiado largo: el máximo es de {maxCaracteres} caracteres. Resúmelo y vuelve a enviarlo.");

        var session = await _store.GetByIdAsync(sessionId);
        if (session is null)
            return ApiResponseDto<InterviewMessageDto>.Fail("Sesión de entrevista no encontrada.");

        if (session.UsuarioId != userId)
            return ApiResponseDto<InterviewMessageDto>.Fail("No tiene acceso a esta sesión.");

        if (session.Estado != "EnCurso")
            return ApiResponseDto<InterviewMessageDto>.Fail("Esta entrevista ya no está en curso.");

        var maxMensajes = int.TryParse(_config["Interview:MaxMensajesPorSesion"], out var mm) ? mm : 50;
        var mensajes = await _store.GetMessagesAsync(sessionId);

        if (mensajes.Count >= maxMensajes)
            return ApiResponseDto<InterviewMessageDto>.Fail(
                "Se alcanzó el límite de mensajes para esta entrevista. Finalize la entrevista.");

        // Persistir mensaje del candidato
        var ordenCandidato = mensajes.Count;
        await _store.AddMessageAsync(sessionId, new InterviewMessage
        {
            Rol = "candidato",
            Contenido = request.Mensaje,
            Orden = ordenCandidato,
            FechaCreacion = DateTime.UtcNow
        });

        await PublishSafeAsync(new RespuestaRecibida
        {
            SessionId = sessionId,
            UserId = userId,
            MensajeId = Guid.NewGuid(), // correlación; el id real es BIGINT
            Orden = ordenCandidato,
            Contenido = request.Mensaje,
            Timestamp = DateTime.UtcNow
        }, nameof(RespuestaRecibida));

        // Construir historial para el chat client
        var chatMessages = BuildChatMessages(session.SystemPrompt, mensajes, request.Mensaje);

        // Conteo de strikes de conducta inapropiada, RECOMPUTADO en cada turno
        // desde el historial de mensajes del candidato (incluyendo el actual).
        // Determinístico — el detector es stateless y los strikes son consistentes
        // entre corridas con el mismo historial.
        var (strikes, actualInapropiado) = CountMisconductStrikes(mensajes, request.Mensaje);
        if (actualInapropiado)
        {
            _logger.LogInformation("Sesión {SessionId}: conducta inapropiada detectada (strike {Strikes}/3)",
                sessionId, strikes);
        }

        // Forzado server-side: en turnos predeterminados se agrega una instrucción al
        // system (ver abajo cómo viaja). Si el mensaje ACTUAL es inapropiado, la
        // instrucción de conducta tiene PRIORIDAD sobre la del turno (un usuario
        // inapropiado en T7 técnica recibe primero el redirect/cierre, no la pregunta
        // técnica forzada), y el total acumulado decide la etapa de la escalada.
        // Solo el mensaje actual la activa: antes bastaba un strike en cualquier punto
        // del historial, y desde ese momento todos los turnos recibían la instrucción de
        // conducta, así que la entrevista nunca llegaba a las técnicas ni al cierre.
        //
        // Los turnos de conducta no avanzan el plan: la 1ª etapa pide repetir la última
        // pregunta, y si esos turnos contaran, cada strike saltaría una conductual o
        // técnica que ya nunca se pediría. proximoTurno solo se usa con el mensaje
        // actual limpio, y entonces todos los strikes son de turnos anteriores.
        var entrevistadorTurnsActuales = mensajes.Count(m => m.Rol == "entrevistador");
        var proximoTurno = entrevistadorTurnsActuales + 1 - strikes;
        var forced = actualInapropiado
            ? BuildMisconductInstruction(strikes)
            : BuildForcedTurnInstruction(session, proximoTurno);
        //
        // La instrucción va en un mensaje de sistema APARTE, justo después del prompt
        // base. Antes se pegaba al final del prompt base; como cambia en cada turno, el
        // prompt completo dejaba de coincidir con la caché de Anthropic y sus ~7 mil
        // tokens se volvían a cobrar enteros en casi todos los turnos. Separado, el
        // prompt base es idéntico en toda la sesión y se lee de la caché.
        // El texto empieza con el mismo separador que antes: un cliente que necesita un
        // solo system (Ollama) concatena las partes y recibe exactamente la misma cadena.
        if (!string.IsNullOrEmpty(forced))
        {
            chatMessages.Insert(1, new ChatMessage
            {
                Role = "system",
                Content = "\n\n=== INSTRUCCIÓN PRIORITARIA PARA TU SIGUIENTE RESPUESTA ==="
                    + "\n(Esta nota es interna, no la cites al candidato.)\n"
                    + forced
            });
        }

        // Llamar al chat client con retry escalonado:
        //   intento 1: input completo (prompt base + instrucción del turno + historial + user)
        //   intento 2: SIN la instrucción del turno — por si confunde al modelo
        //   intento 3: con el modelo local, historial recortado a los últimos 6 mensajes
        //              por si se desbordó su contexto. Con Claude (1M tokens, muy por
        //              encima de lo que ocupa una entrevista) recortar no rescata nada y
        //              solo hace que el entrevistador olvide la conversación: se repite
        //              la petición completa.
        // Si los 3 fallan, borramos el mensaje del candidato y devolvemos error.
        string respuesta = string.Empty;
        const int maxIntentos = 3;
        Exception? ultimoError = null;
        var recortarEnUltimoIntento = ServiceExtensions.ResolverProveedorLlm(_config) == ProveedorLlm.Ollama;

        for (int intento = 1; intento <= maxIntentos; intento++)
        {
            List<ChatMessage> msgs;
            if (intento == 1)
            {
                msgs = chatMessages;
            }
            else if (intento == 2)
            {
                // Solo el prompt base (índice 0) y la conversación, sin la instrucción del turno
                msgs = chatMessages.Where((m, i) => i == 0 || m.Role != "system").ToList();
            }
            else
            {
                msgs = recortarEnUltimoIntento
                    ? RecortarHistorial(chatMessages, mantenerUltimos: 6)
                    : chatMessages;
            }

            try
            {
                var turnResult = await _chat.ChatAsync(new ChatRequest
                {
                    Messages = msgs,
                    SessionId = sessionId,
                    Stage = "turn"
                });
                respuesta = turnResult.Content;
                if (!string.IsNullOrWhiteSpace(respuesta))
                {
                    if (intento > 1)
                        _logger.LogInformation("Sesión {SessionId}: recuperado en intento {Intento} con estrategia degradada",
                            sessionId, intento);
                    break;
                }

                _logger.LogWarning("Sesión {SessionId}: chat client devolvió respuesta vacía (intento {Intento}/{Max}, msgs={Count}, error={Error})",
                    sessionId, intento, maxIntentos, msgs.Count, turnResult.Error);
            }
            catch (Exception ex)
            {
                ultimoError = ex;
                _logger.LogWarning(ex, "Sesión {SessionId}: error en chat client (intento {Intento}/{Max})",
                    sessionId, intento, maxIntentos);
            }
        }

        if (string.IsNullOrWhiteSpace(respuesta))
        {
            // Limpieza: el mensaje del candidato ya está en BD pero nunca tuvo respuesta.
            // Lo borramos para que el frontend pueda reintentar sin duplicarlo.
            _logger.LogError(ultimoError, "Sesión {SessionId}: chat client no entregó respuesta válida tras {Max} intentos. Eliminando mensaje del candidato para permitir retry limpio.",
                sessionId, maxIntentos);
            await _store.DeleteMessageByOrdenAsync(sessionId, ordenCandidato);

            return ApiResponseDto<InterviewMessageDto>.Fail(
                "El entrevistador tardó demasiado en responder. Por favor reenvía tu mensaje.");
        }

        // Detectar marcador de fin — tolerante a TODAS las variantes que el LLM inventa:
        // [FIN_ENTREVISTA], (Fin_Entrevista), **FIN_ENTREVISTA**, [Fin Entrevista],
        // **[FIN_ENTREVISTA]**, "FIN_ENTREVISTA", o simplemente FIN_ENTREVISTA solo.
        var marcadorRegex = new System.Text.RegularExpressions.Regex(
            @"[\[\(\*""']{0,3}\s*FIN[_\s]+ENTREVISTA\s*[\]\)\*""']{0,3}",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var match = marcadorRegex.Match(respuesta);
        var entrevistaFinalizada = match.Success;
        if (entrevistaFinalizada)
        {
            respuesta = marcadorRegex.Replace(respuesta, "").TrimEnd();
        }
        else if (LooksLikeFarewell(respuesta))
        {
            // El LLM cerró pero olvidó el marcador. Lo agregamos del lado servidor
            // para que el frontend dispare la evaluación automáticamente.
            _logger.LogInformation("Sesión {SessionId}: detectada despedida sin marcador, agregando [FIN_ENTREVISTA] del lado servidor", sessionId);
            entrevistaFinalizada = true;
        }

        // Persistir respuesta del entrevistador
        var ordenEntrevistador = ordenCandidato + 1;
        await _store.AddMessageAsync(sessionId, new InterviewMessage
        {
            Rol = "entrevistador",
            Contenido = respuesta,
            Orden = ordenEntrevistador,
            FechaCreacion = DateTime.UtcNow
        });

        return ApiResponseDto<InterviewMessageDto>.Ok(new InterviewMessageDto
        {
            Rol = "entrevistador",
            Contenido = respuesta,
            Timestamp = DateTime.UtcNow,
            EntrevistaFinalizada = entrevistaFinalizada
        }, "Respuesta del entrevistador recibida");
    }

    // ── EndInterviewAsync ───────────────────────────────────

    public async Task<ApiResponseDto<InterviewEvaluationDto>> EndInterviewAsync(
        Guid sessionId, Guid userId)
    {
        var session = await _store.GetByIdAsync(sessionId);
        if (session is null)
            return ApiResponseDto<InterviewEvaluationDto>.Fail("Sesión de entrevista no encontrada.");

        if (session.UsuarioId != userId)
            return ApiResponseDto<InterviewEvaluationDto>.Fail("No tiene acceso a esta sesión.");

        if (session.Estado == "Finalizada")
        {
            // Si ya fue evaluada, retornar la evaluación existente
            if (session.EvaluacionJson is not null)
            {
                var existing = JsonSerializer.Deserialize<InterviewEvaluationDto>(
                    session.EvaluacionJson, JsonOptions);
                if (existing is not null)
                    return ApiResponseDto<InterviewEvaluationDto>.Ok(existing, "Evaluación ya existente");
            }
        }

        if (session.Estado != "EnCurso")
            return ApiResponseDto<InterviewEvaluationDto>.Fail("Esta entrevista no está en curso.");

        var mensajes = await _store.GetMessagesAsync(sessionId);

        // Verificar que hubo conversación (al menos 1 respuesta del candidato)
        if (!mensajes.Any(m => m.Rol == "candidato"))
            return ApiResponseDto<InterviewEvaluationDto>.Fail(
                "No se puede evaluar una entrevista sin respuestas del candidato.");

        // Construir prompt de evaluación
        var promptEvaluacion = BuildEvaluationPrompt(session, mensajes);

        // Llamar al chat client para evaluación (con retry para JSON)
        InterviewEvaluationDto? evaluacion = null;
        const int maxRetries = 2;

        for (int intento = 0; intento <= maxRetries; intento++)
        {
            string respuestaJson;
            try
            {
                var evalResult = await _chat.ChatAsync(new ChatRequest
                {
                    Messages = new List<ChatMessage>
                    {
                        new() { Role = "system", Content = "Eres un evaluador experto. Responde EXCLUSIVAMENTE con JSON válido, sin markdown ni texto adicional." },
                        new() { Role = "user", Content = promptEvaluacion }
                    },
                    Temperature = 0.3f,
                    // Subido de 2048 a 8192: el JSON de evaluación enriquecido
                    // (con calidadSTAR, competencias con peso, tiposDeFalla,
                    // nivelDemostrado, roadmapMejora) excede los 2048 tokens
                    // y se truncaba mid-JSON, haciendo fallar el parseo en
                    // los 3 intentos y cayendo al fallback.
                    MaxTokens = 8192,
                    SessionId = session.Id,
                    Stage = "evaluation"
                });
                respuestaJson = evalResult.Content;
                if (string.IsNullOrWhiteSpace(respuestaJson))
                    throw new InvalidOperationException(evalResult.Error ?? "Respuesta vacía");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al comunicarse con el chat client para evaluación (intento {Intento})", intento + 1);
                if (intento == maxRetries)
                    return ApiResponseDto<InterviewEvaluationDto>.Fail(
                        "Error al comunicarse con el servicio de IA para la evaluación.");
                continue;
            }

            evaluacion = TryParseEvaluation(respuestaJson);
            if (evaluacion is not null) break;

            _logger.LogWarning("Intento {Intento}: chat client no devolvió JSON válido para evaluación", intento + 1);
        }

        evaluacion ??= BuildFallbackEvaluation();

        // Actualizar sesión
        session.Estado = "Finalizada";
        session.FechaFin = DateTime.UtcNow;
        session.EvaluacionJson = JsonSerializer.Serialize(evaluacion, JsonOptions);
        await _store.UpdateAsync(session);

        await _audit.LogAsync(userId, "INTERVIEW_END", "InterviewSessions",
            session.Id.ToString(), null, session.EvaluacionJson);

        var duracionSegundos = (int)((session.FechaFin ?? DateTime.UtcNow) - session.FechaInicio).TotalSeconds;
        await PublishSafeAsync(new SesionFinalizada
        {
            SessionId = session.Id,
            UserId = userId,
            EvaluacionJson = session.EvaluacionJson ?? string.Empty,
            DuracionSegundos = duracionSegundos,
            TotalMensajes = mensajes.Count(m => m.Rol != "system"),
            Timestamp = DateTime.UtcNow
        }, nameof(SesionFinalizada));

        return ApiResponseDto<InterviewEvaluationDto>.Ok(evaluacion, "Entrevista evaluada exitosamente");
    }

    // ── GetSessionAsync ─────────────────────────────────────

    public async Task<ApiResponseDto<InterviewSessionDto>> GetSessionAsync(
        Guid sessionId, Guid userId)
    {
        var session = await _store.GetByIdAsync(sessionId);
        if (session is null)
            return ApiResponseDto<InterviewSessionDto>.Fail("Sesión de entrevista no encontrada.");

        if (session.UsuarioId != userId)
            return ApiResponseDto<InterviewSessionDto>.Fail("No tiene acceso a esta sesión.");

        var mensajes = session.Mensajes?
            .Where(m => m.Rol != "system")
            .OrderBy(m => m.Orden)
            .ToList() ?? new List<InterviewMessage>();

        return ApiResponseDto<InterviewSessionDto>.Ok(
            MapToSessionDto(session, mensajes), "Sesión obtenida exitosamente");
    }

    // ── GetUserSessionsAsync ────────────────────────────────

    public async Task<ApiResponseDto<PaginatedResult<InterviewSessionListDto>>> GetUserSessionsAsync(
        Guid userId, int page, int pageSize)
    {
        var (items, totalCount) = await _store.GetByUserPaginatedAsync(userId, page, pageSize);

        var result = new PaginatedResult<InterviewSessionListDto>
        {
            Items = items.Select(MapToListDto).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };

        return ApiResponseDto<PaginatedResult<InterviewSessionListDto>>.Ok(result);
    }

    // ══════════════════════════════════════════════════════════
    //  MÉTODOS PRIVADOS
    // ══════════════════════════════════════════════════════════

    private static List<string> ValidateStartRequest(StartInterviewRequestDto request)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.TipoEntrevista) ||
            !TiposValidos.Contains(request.TipoEntrevista))
            errors.Add("El tipo de entrevista debe ser 'tecnica', 'behavioral' o 'mixta'.");

        if (string.IsNullOrWhiteSpace(request.Nivel) ||
            !NivelesValidos.Contains(request.Nivel))
            errors.Add("El nivel debe ser 'Junior', 'Mid' o 'Senior'.");

        var tipo = request.TipoEntrevista?.ToLowerInvariant();
        if (tipo is "tecnica" or "mixta" && string.IsNullOrWhiteSpace(request.Tecnologia))
            errors.Add("La tecnología es requerida para entrevistas técnicas o mixtas.");

        if (request.DuracionMinutos < 5 || request.DuracionMinutos > 120)
            errors.Add("La duración debe estar entre 5 y 120 minutos.");

        return errors;
    }

    // Resuelve los marcadores de identidad de la plantilla. El prompt estaba
    // escrito enteramente en femenino y pedia "varia tu nombre cada vez", asi
    // que el modelo inventaba un nombre distinto por sesion sin garantia de que
    // concordara con el genero del texto ni con la voz. Ahora el nombre y el
    // genero se imponen desde el sorteo de la persona.
    private static string AplicarPersona(string prompt, PersonaEntrevistador persona)
    {
        var femenino = persona.Genero == GeneroVoz.Femenino;

        return prompt
            .Replace("{{NOMBRE_ENTREVISTADOR}}", persona.Nombre)
            .Replace("{{ARTICULO_ROL}}", femenino ? "una" : "un")
            .Replace("{{ROL_MAYUS}}", femenino ? "ENTREVISTADORA" : "ENTREVISTADOR")
            .Replace("{{ROL}}", femenino ? "entrevistadora" : "entrevistador")
            .Replace("{{GENERO_GRAMATICAL}}", femenino ? "femenino" : "masculino")
            .Replace("{{O_A}}", femenino ? "a" : "o");
    }

    private static string BuildSystemPrompt(
        string tipo, string? tecnologia, string nivel,
        List<QdrantSearchResult> contextoTecnico,
        List<QdrantSearchResult> documentosTecnicos,
        List<BehavioralQuestionContext> contextoBehavioral,
        PersonaEntrevistador persona)
    {
        var descripcionNivel = nivel switch
        {
            "Junior" => "Valida fundamentos, sintaxis básica, conceptos core. Sé paciente y guía al candidato. Preguntas directas, no trampas.",
            "Mid" => "Asume conocimiento de fundamentos. Pregunta sobre diseño, patrones, trade-offs. Espera que justifique decisiones técnicas con experiencia real.",
            "Senior" => "Pregunta sobre arquitectura, escalabilidad, liderazgo técnico, mentoring. Presenta escenarios complejos con restricciones. Espera que cuestione supuestos y proponga alternativas.",
            _ => ""
        };

        var prompt = ReadEmbeddedPrompt("system-interview.txt")
            .Replace("{{TIPO}}", tipo)
            .Replace("{{TECNOLOGIA}}", tecnologia ?? "General")
            .Replace("{{NIVEL}}", nivel)
            .Replace("{{DESCRIPCION_NIVEL}}", descripcionNivel);

        prompt = AplicarPersona(prompt, persona);

        // Bloque de contexto técnico
        if (contextoTecnico.Count > 0)
        {
            prompt += "\n\nCONTEXTO TÉCNICO (usa estas preguntas como guía, no las leas textualmente):";
            prompt += "\n---";
            for (int i = 0; i < contextoTecnico.Count; i++)
            {
                var q = contextoTecnico[i];
                prompt += $"\n{i + 1}. ";
                if (!string.IsNullOrWhiteSpace(q.QuestionText))
                    prompt += $"[Pregunta] {q.QuestionText}\n";
                if (!string.IsNullOrWhiteSpace(q.Text) && q.Text != q.QuestionText)
                    prompt += $"   Contexto: {q.Text}\n";
            }
            prompt += "---";
            prompt += "\nReformula estas preguntas con tu propio estilo. Puedes combinar temas o crear variaciones basadas en las respuestas del candidato.";
        }

        // Bloque de documentos técnicos (material de referencia)
        if (documentosTecnicos.Count > 0)
        {
            prompt += "\n\nMATERIAL DE REFERENCIA (usa este conocimiento para evaluar respuestas y formular preguntas más profundas):";
            prompt += "\n---";
            for (int i = 0; i < documentosTecnicos.Count; i++)
            {
                var doc = documentosTecnicos[i];
                var contenido = !string.IsNullOrWhiteSpace(doc.Text) ? doc.Text : doc.QuestionText;
                if (!string.IsNullOrWhiteSpace(contenido))
                {
                    prompt += $"\n{i + 1}. {contenido}";
                    if (!string.IsNullOrWhiteSpace(doc.SourceName))
                        prompt += $"\n   Fuente: {doc.SourceName}";
                    prompt += "\n";
                }
            }
            prompt += "---";
            prompt += "\nEste material es tu referencia interna. No lo cites textualmente al candidato, pero úsalo para verificar la precisión de sus respuestas y para hacer follow-ups más específicos.";
        }

        // Behavioral — wording sincronizado con BuildSystemPromptForProfile (idéntico).
        if (contextoBehavioral.Count > 0)
        {
            prompt += $"\n\nTEMAS CONDUCTUALES PARA ESTA ENTREVISTA ({contextoBehavioral.Count} temas — método STAR):";
            prompt += $"\nDurante la entrevista cubre los {contextoBehavioral.Count} temas siguientes, intercalándolos entre las preguntas técnicas. Cubre todos los temas — son los que esta empresa evalúa para esta posición. Para cada respuesta busca estructura STAR (Situación, Tarea, Acción, Resultado).";
            prompt += "\n---";
            for (int i = 0; i < contextoBehavioral.Count; i++)
            {
                var q = contextoBehavioral[i];
                prompt += $"\nTema {i + 1} — Competencia: {q.Competency}";
                prompt += $"\n  Pregunta sugerida (puedes reformular con tu estilo): \"{q.QuestionText}\"";
                if (q.EvaluationCriteria.Count > 0)
                    prompt += $"\n  Qué buscar en la respuesta: {string.Join("; ", q.EvaluationCriteria)}";
                if (q.RedFlags.Count > 0)
                    prompt += $"\n  Señales de alerta: {string.Join("; ", q.RedFlags)}";
            }
            prompt += "\n---";
            prompt += "\nUsa los criterios y señales de alerta para hacer follow-ups y para tu evaluación final. Si el candidato no estructura su respuesta tipo STAR, guíalo con \"¿cuál fue la situación específica?\".";
        }

        return prompt;
    }

    // Variante del system prompt para entrevistas multi-tech con perfil (Fase 2).
    // Reutiliza la plantilla existente y añade un bloque de PERFIL+TECS+instrucción
    // de preguntas cruzadas antes de los bloques de contexto.
    private static string BuildSystemPromptForProfile(
        string tipo, string profileName, string profileDescription, string nivel,
        List<string> techs,
        List<QdrantSearchResult> contextoTecnico,
        List<QdrantSearchResult> documentosTecnicos,
        List<BehavioralQuestionContext> contextoBehavioral,
        PersonaEntrevistador persona)
    {
        var tecnologiaLabel = techs.Count == 0
            ? "General"
            : techs.Count == 1
                ? techs[0]
                : string.Join(", ", techs);

        var descripcionNivel = nivel switch
        {
            "Junior" => "Valida fundamentos, sintaxis básica, conceptos core. Sé paciente y guía al candidato. Preguntas directas, no trampas.",
            "Mid" => "Asume conocimiento de fundamentos. Pregunta sobre diseño, patrones, trade-offs. Espera que justifique decisiones técnicas con experiencia real.",
            "Senior" => "Pregunta sobre arquitectura, escalabilidad, liderazgo técnico, mentoring. Presenta escenarios complejos con restricciones. Espera que cuestione supuestos y proponga alternativas.",
            _ => ""
        };

        var prompt = ReadEmbeddedPrompt("system-interview.txt")
            .Replace("{{TIPO}}", tipo)
            .Replace("{{TECNOLOGIA}}", tecnologiaLabel)
            .Replace("{{NIVEL}}", nivel)
            .Replace("{{DESCRIPCION_NIVEL}}", descripcionNivel);

        prompt = AplicarPersona(prompt, persona);

        // Bloque de perfil (Fase 2)
        prompt += "\n\nPERFIL DEL CANDIDATO:";
        prompt += $"\n- Puesto: {profileName}";
        if (!string.IsNullOrWhiteSpace(profileDescription))
            prompt += $"\n- Descripción: {profileDescription}";
        prompt += $"\n- Nivel objetivo: {nivel}";
        if (techs.Count > 0)
        {
            prompt += "\n- Stack elegido para la entrevista:";
            foreach (var t in techs) prompt += $"\n    · {t}";
        }

        // Instrucción de preguntas cruzadas (multi-tech)
        if (techs.Count >= 2)
        {
            prompt += "\n\nPREGUNTAS CRUZADAS:";
            prompt += "\nAl menos 2 de tus preguntas técnicas deben combinar DOS o más tecnologías del stack (ej. integración, flujo end-to-end, decisiones arquitectónicas que toquen varias). No dejes tecnologías sin tocar si son parte del stack elegido.";
        }

        // Bloque de contexto técnico
        if (contextoTecnico.Count > 0)
        {
            prompt += "\n\nCONTEXTO TÉCNICO (usa estas preguntas como guía, no las leas textualmente):";
            prompt += "\n---";
            for (int i = 0; i < contextoTecnico.Count; i++)
            {
                var q = contextoTecnico[i];
                prompt += $"\n{i + 1}. ";
                if (!string.IsNullOrWhiteSpace(q.QuestionText))
                    prompt += $"[Pregunta] {q.QuestionText}\n";
                if (!string.IsNullOrWhiteSpace(q.Text) && q.Text != q.QuestionText)
                    prompt += $"   Contexto: {q.Text}\n";
            }
            prompt += "---";
            prompt += "\nReformula estas preguntas con tu propio estilo. Puedes combinar temas o crear variaciones basadas en las respuestas del candidato.";
        }

        // Material de referencia
        if (documentosTecnicos.Count > 0)
        {
            prompt += "\n\nMATERIAL DE REFERENCIA (usa este conocimiento para evaluar respuestas y formular preguntas más profundas):";
            prompt += "\n---";
            for (int i = 0; i < documentosTecnicos.Count; i++)
            {
                var doc = documentosTecnicos[i];
                var contenido = !string.IsNullOrWhiteSpace(doc.Text) ? doc.Text : doc.QuestionText;
                if (!string.IsNullOrWhiteSpace(contenido))
                {
                    prompt += $"\n{i + 1}. {contenido}";
                    if (!string.IsNullOrWhiteSpace(doc.SourceName))
                        prompt += $"\n   Fuente: {doc.SourceName}";
                    prompt += "\n";
                }
            }
            prompt += "---";
            prompt += "\nEste material es tu referencia interna. No lo cites textualmente al candidato, pero úsalo para verificar la precisión de sus respuestas y para hacer follow-ups más específicos.";
        }

        // Behavioral — wording sincronizado con BuildSystemPrompt (mismo bloque para
        // que el LLM reciba la misma instrucción independientemente del path de entrada).
        if (contextoBehavioral.Count > 0)
        {
            prompt += $"\n\nTEMAS CONDUCTUALES PARA ESTA ENTREVISTA ({contextoBehavioral.Count} temas — método STAR):";
            prompt += $"\nDurante la entrevista cubre los {contextoBehavioral.Count} temas siguientes, intercalándolos entre las preguntas técnicas. Cubre todos los temas — son los que esta empresa evalúa para esta posición. Para cada respuesta busca estructura STAR (Situación, Tarea, Acción, Resultado).";
            prompt += "\n---";
            for (int i = 0; i < contextoBehavioral.Count; i++)
            {
                var q = contextoBehavioral[i];
                prompt += $"\nTema {i + 1} — Competencia: {q.Competency}";
                prompt += $"\n  Pregunta sugerida (puedes reformular con tu estilo): \"{q.QuestionText}\"";
                if (q.EvaluationCriteria.Count > 0)
                    prompt += $"\n  Qué buscar en la respuesta: {string.Join("; ", q.EvaluationCriteria)}";
                if (q.RedFlags.Count > 0)
                    prompt += $"\n  Señales de alerta: {string.Join("; ", q.RedFlags)}";
            }
            prompt += "\n---";
            prompt += "\nUsa los criterios y señales de alerta para hacer follow-ups y para tu evaluación final. Si el candidato no estructura su respuesta tipo STAR, guíalo con \"¿cuál fue la situación específica?\".";
        }

        return prompt;
    }

    private static string BuildEvaluationPrompt(InterviewSession session, List<InterviewMessage> mensajes)
    {
        var historial = string.Join("\n", mensajes
            .Where(m => m.Rol != "system")
            .OrderBy(m => m.Orden)
            .Select(m =>
            {
                var rol = m.Rol == "entrevistador" ? "Entrevistador" : "Candidato";
                return $"{rol}: {m.Contenido}";
            }));

        var competenciasBehavioral = session.TipoEntrevista is "behavioral" or "mixta"
            ? "\n- Competencias conductuales (liderazgo, trabajo en equipo, adaptabilidad)"
            : "";

        return ReadEmbeddedPrompt("system-evaluation.txt")
            .Replace("{{HISTORIAL}}", historial)
            .Replace("{{TIPO}}", session.TipoEntrevista)
            .Replace("{{TECNOLOGIA}}", session.Tecnologia ?? "General")
            .Replace("{{NIVEL}}", session.Nivel)
            .Replace("{{COMPETENCIAS_BEHAVIORAL}}", competenciasBehavioral);
    }

    // Schedule en BLOQUES: primero las 5 conductuales, después las 5 técnicas.
    // Estructura más natural y fácil de seguir para el LLM (cada fase es un "modo"
    // claro), evita el loop infinito de cuando se intercalaba.
    //
    //   turno 1  → opener (ConfigureInterviewAsync — warm-up conversacional, libre)
    //
    //   ── BLOQUE CONDUCTUAL ──
    //   turno 2  → conductual #0
    //   turno 3  → conductual #1
    //   turno 4  → conductual #2
    //   turno 5  → conductual #3
    //   turno 6  → conductual #4
    //
    //   ── BLOQUE TÉCNICO ──
    //   turno 7  → técnica
    //   turno 8  → técnica
    //   turno 9  → técnica
    //   turno 10 → técnica
    //   turno 11 → técnica
    //
    //   turno 12 → cierre con [FIN_ENTREVISTA]
    //
    // Total: opener + 5 conductuales + 5 técnicas + cierre = 12 turnos.
    private static readonly Dictionary<int, int> ForcedBehavioralSchedule = new()
    {
        { 2, 0 }, { 3, 1 }, { 4, 2 }, { 5, 3 }, { 6, 4 }
    };
    private static readonly HashSet<int> ForcedTechnicalTurns = new()
    {
        7, 8, 9, 10, 11
    };
    // Subido de 12 a 14 para acomodar la nueva FASE 4 — PREGUNTAS DEL CANDIDATO
    // del prompt enriquecido (1-2 turnos antes del cierre).
    private const int TurnoCierreObligatorio = 14;

    // Cuenta strikes de conducta inapropiada recomputando sobre el historial del
    // candidato + el mensaje entrante. Determinístico: el detector es stateless,
    // así que el mismo historial siempre produce el mismo conteo. Devuelve también
    // si el mensaje entrante (el último evaluado) es inapropiado.
    private (int Strikes, bool ActualInapropiado) CountMisconductStrikes(
        IReadOnlyList<InterviewMessage> historial, string mensajeActual)
    {
        int strikes = 0;
        string? previo = null;
        bool previoRespondido = false;

        // La repetición exacta solo se compara contra un mensaje que el entrevistador ya
        // respondió. Un mensaje sin respuesta que llega otra vez idéntico es un reenvío
        // tras un error (tiempo agotado, red caída), no spam.
        bool Evaluar(string mensaje)
        {
            var inapropiado = _misconduct.Analyze(mensaje, previoRespondido ? previo : null).IsInappropriate;
            if (inapropiado) strikes++;
            previo = mensaje;
            previoRespondido = false;
            return inapropiado;
        }

        foreach (var m in historial.Where(m => m.Rol is "candidato" or "entrevistador").OrderBy(m => m.Orden))
        {
            if (m.Rol == "entrevistador")
                previoRespondido = true;
            else
                Evaluar(m.Contenido);
        }

        var actualInapropiado = Evaluar(mensajeActual);
        return (strikes, actualInapropiado);
    }

    // Instrucción forzada que reemplaza la de turno cuando hay strikes.
    // Etapas alineadas con la sección "CONDUCTA INAPROPIADA" del system prompt.
    private static string BuildMisconductInstruction(int strikes)
    {
        return strikes switch
        {
            1 =>
                "El candidato envió un mensaje INAPROPIADO (1ª vez en esta entrevista). " +
                "Aplica la 1ª etapa: responde con calma, dale el beneficio de la duda, " +
                "redirige con algo como \"entiendo que las entrevistas pueden ser tensas, " +
                "te pido que mantengamos un tono profesional para poder seguir\" y luego " +
                "repite tu última pregunta como si nada y continúa la entrevista. " +
                "NO menciones strikes ni etapas al candidato. NO cierres la entrevista todavía.",

            2 =>
                "El candidato volvió a ser INAPROPIADO (2ª vez en esta entrevista). " +
                "Aplica la 2ª etapa: cambia el tono a preocupación genuina (NO regaño). " +
                "Pregunta directo y empático, algo equivalente a \"noto que algo no anda bien. " +
                "¿Estás bien? ¿Te encuentras en condiciones de continuar la entrevista, o " +
                "prefieres que la dejemos aquí?\". Esto es explícitamente su última " +
                "oportunidad. NO cierres todavía — espera su respuesta.",

            _ =>
                "El candidato fue INAPROPIADO por 3ª vez en esta entrevista. " +
                "CIERRA la entrevista AHORA con dignidad y brevedad. Responde algo como " +
                "\"entiendo. Vamos a cerrar la entrevista aquí. Te deseo lo mejor\". " +
                "NO moralices, NO expliques las razones del cierre, NO des una clase de " +
                "comportamiento. Después EN UNA NUEVA LÍNEA al final escribe el token: " +
                "[FIN_ENTREVISTA]"
        };
    }

    private static string? BuildForcedTurnInstruction(InterviewSession session, int proximoTurno)
    {
        var partes = new List<string>();

        if (ForcedBehavioralSchedule.TryGetValue(proximoTurno, out var idx))
        {
            var behaviorals = ExtractBehavioralFromContext(session.ContextoRecuperado);
            if (idx < behaviorals.Count)
            {
                var q = behaviorals[idx];
                partes.Add(
                    $"Para tu próxima pregunta toca un tema conductual sobre {q.Competency}. " +
                    $"Pregúntale algo equivalente a: \"{q.QuestionText}\" — reformulado con tu estilo natural. " +
                    $"Da primero un feedback breve a su respuesta anterior. No hagas técnica en este turno.");
            }
        }
        else if (ForcedTechnicalTurns.Contains(proximoTurno))
        {
            partes.Add(
                "Para tu próxima pregunta toca un tema TÉCNICO sobre la tecnología que se está evaluando. " +
                "Elige un tema concreto que NO hayas cubierto en preguntas anteriores de esta entrevista " +
                "(repasa mentalmente los temas técnicos ya tratados y selecciona uno distinto). " +
                "NO hagas conductual en este turno — los temas conductuales se cubren en otros turnos.");
        }

        if (proximoTurno >= TurnoCierreObligatorio)
        {
            partes.Add(
                "La entrevista TERMINA en este turno. NO hagas otra pregunta. NO sigas con más " +
                "temas técnicos ni conductuales — la conversación llegó a su fin. Tu respuesta " +
                "debe ser SOLO una despedida breve (1-2 oraciones, sin resumir lo que dijo el " +
                "candidato, sin evaluar) y EN UNA NUEVA LÍNEA al final escribe el token: " +
                "[FIN_ENTREVISTA]");
        }

        return partes.Count > 0 ? string.Join("\n\n", partes) : null;
    }

    // Para retry de último recurso: conserva el system principal + últimos N turnos
    // de conversación. Útil si el LLM colapsa por contexto desbordado.
    private static List<ChatMessage> RecortarHistorial(List<ChatMessage> originales, int mantenerUltimos)
    {
        // Los mensajes de sistema (prompt base e instrucción del turno) se conservan siempre
        var sistema = originales.Where(m => m.Role == "system");
        var ultimos = originales.Where(m => m.Role != "system").TakeLast(mantenerUltimos);
        return sistema.Concat(ultimos).ToList();
    }

    // Detecta despedidas típicas para auto-cerrar cuando el LLM olvida el marcador.
    // Pide presencia de AL MENOS 2 señales de despedida + ausencia de pregunta abierta.
    private static bool LooksLikeFarewell(string respuesta)
    {
        if (string.IsNullOrWhiteSpace(respuesta)) return false;

        var texto = respuesta.ToLowerInvariant();

        // Señales típicas de despedida — necesita 2+ para evitar falsos positivos
        // cuando el entrevistador cierra un tema sin cerrar la entrevista.
        string[] señales = {
            "agradecerte por tu tiempo", "gracias por tu tiempo",
            "gracias por compartir tu tiempo", "muchas gracias por compartir",
            "ha sido un placer", "fue un placer", "fue un gusto",
            "cerramos la entrevista", "damos por concluida", "damos por finalizada",
            "concluimos la entrevista", "finalizamos la entrevista",
            "esta entrevista haya sido útil", "esta entrevista llega a su fin",
            "te deseo éxito", "mucho éxito en", "muchos éxitos", "te deseo mucha suerte",
            "esto concluye", "esto da por finalizada", "esto da por concluida",
            "hemos cubierto todo", "hemos terminado", "hemos llegado al final",
            "no dudes en preguntar", "ha sido enriquecedor"
        };

        var hits = señales.Count(s => texto.Contains(s));
        if (hits < 2) return false;

        // Si todavía hay pregunta abierta, no es despedida real
        var ultimasLineas = texto.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
        if (ultimasLineas.EndsWith("?") || ultimasLineas.Contains("¿")) return false;

        return true;
    }

    private static List<BehavioralQuestionContext> ExtractBehavioralFromContext(string? contextoJson)
    {
        if (string.IsNullOrWhiteSpace(contextoJson)) return new List<BehavioralQuestionContext>();
        try
        {
            using var doc = JsonDocument.Parse(contextoJson);
            if (!doc.RootElement.TryGetProperty("behavioral", out var arr))
                return new List<BehavioralQuestionContext>();
            return JsonSerializer.Deserialize<List<BehavioralQuestionContext>>(arr.GetRawText(), JsonOptions)
                ?? new List<BehavioralQuestionContext>();
        }
        catch
        {
            return new List<BehavioralQuestionContext>();
        }
    }

    private static List<ChatMessage> BuildChatMessages(
        string systemPrompt, List<InterviewMessage> historial, string mensajeActual)
    {
        var messages = new List<ChatMessage>
        {
            new() { Role = "system", Content = systemPrompt }
        };

        foreach (var msg in historial.Where(m => m.Rol != "system").OrderBy(m => m.Orden))
        {
            var role = msg.Rol == "entrevistador" ? "assistant" : "user";
            messages.Add(new ChatMessage { Role = role, Content = msg.Contenido });
        }

        // Agregar el mensaje actual del candidato
        messages.Add(new ChatMessage { Role = "user", Content = mensajeActual });

        return messages;
    }

    private static InterviewEvaluationDto? TryParseEvaluation(string respuesta)
    {
        try
        {
            // Intentar extraer JSON si viene envuelto en markdown
            var json = respuesta.Trim();
            var startIdx = json.IndexOf('{');
            var endIdx = json.LastIndexOf('}');
            if (startIdx >= 0 && endIdx > startIdx)
                json = json[startIdx..(endIdx + 1)];

            return JsonSerializer.Deserialize<InterviewEvaluationDto>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static InterviewEvaluationDto BuildFallbackEvaluation()
    {
        return new InterviewEvaluationDto
        {
            PuntuacionGeneral = 0,
            NivelEvaluado = "N/A",
            Competencias = new List<CompetenciaEvaluadaDto>(),
            ResumenGeneral = "No se pudo generar la evaluación automática. Revise la entrevista manualmente.",
            Fortalezas = new List<string>(),
            AreasDeMejora = new List<AreaDeMejoraDto>(),
            Recomendacion = "Con reservas"
        };
    }

    private static string? SerializeContext(
        List<QdrantSearchResult> tecnico, List<QdrantSearchResult> documentos, List<BehavioralQuestionContext> behavioral)
    {
        if (tecnico.Count == 0 && documentos.Count == 0 && behavioral.Count == 0) return null;

        return JsonSerializer.Serialize(new { tecnico, documentos, behavioral }, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    private static string ReadEmbeddedPrompt(string fileName)
    {
        var assembly = typeof(InterviewService).Assembly;
        var resourceName = $"Interview_Base.Prompts.{fileName}";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Prompt no encontrado: {resourceName}");
        using var reader = new System.IO.StreamReader(stream);
        return reader.ReadToEnd();
    }

    // ── Mappers ─────────────────────────────────────────────

    private static InterviewSessionDto MapToSessionDto(InterviewSession session, List<InterviewMessage> mensajes)
    {
        // Filtrar mensajes de sistema para el cliente
        var mensajesVisibles = mensajes.Where(m => m.Rol != "system").ToList();

        return new InterviewSessionDto
        {
            Id = session.Id,
            TipoEntrevista = session.TipoEntrevista,
            Tecnologia = session.Tecnologia,
            Nivel = session.Nivel,
            Estado = session.Estado,
            FechaInicio = session.FechaInicio,
            FechaFin = session.FechaFin,
            DuracionMinutos = session.DuracionMinutos,
            TotalMensajes = mensajesVisibles.Count,
            EntrevistadorNombre = session.EntrevistadorNombre,
            EntrevistadorGenero = session.EntrevistadorGenero,
            VozSid = session.VozSid,
            Mensajes = mensajesVisibles.Select(m => new InterviewMessageDto
            {
                Rol = m.Rol,
                Contenido = m.Contenido,
                Timestamp = m.FechaCreacion
            }).ToList()
        };
    }

    private static InterviewSessionListDto MapToListDto(InterviewSession session)
    {
        double? puntuacion = null;
        if (session.EvaluacionJson is not null)
        {
            try
            {
                var eval = JsonSerializer.Deserialize<InterviewEvaluationDto>(
                    session.EvaluacionJson, JsonOptions);
                puntuacion = eval?.PuntuacionGeneral;
            }
            catch { /* ignorar errores de parseo */ }
        }

        return new InterviewSessionListDto
        {
            Id = session.Id,
            TipoEntrevista = session.TipoEntrevista,
            Tecnologia = session.Tecnologia,
            Nivel = session.Nivel,
            Estado = session.Estado,
            FechaInicio = session.FechaInicio,
            FechaFin = session.FechaFin,
            TotalMensajes = session.Mensajes?.Count(m => m.Rol != "system") ?? 0,
            PuntuacionGeneral = puntuacion
        };
    }
}
