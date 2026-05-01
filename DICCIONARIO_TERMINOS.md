# Diccionario de Términos y Técnicas — InterviewSimulator

> **Propósito:** Glosario unificado del proyecto, organizado por los **tres prototipos** que conforman el sistema y por las **técnicas transversales** empleadas. Sirve como referencia rápida para entender vocabulario técnico, decisiones de diseño y cómo cada prototipo modificó al anterior.
>
> **Documento autoritativo de implementación:** `PROJECT_DOCUMENTATION.md`. Si hay discrepancia, prevalece ese archivo.
>
> **Última actualización:** Abril 2026

---

## Tabla de Contenidos

1. [Términos transversales (toda la plataforma)](#1-términos-transversales-toda-la-plataforma)
2. [Prototipo 1 — Entrevista Básica (CRUD de Usuarios + Sesión)](#2-prototipo-1--entrevista-básica-crud-de-usuarios--sesión)
3. [Prototipo 2 — Scraping + RAG (pipeline de datos)](#3-prototipo-2--scraping--rag-pipeline-de-datos)
4. [Prototipo 3 — LLM (entrevistador con IA)](#4-prototipo-3--llm-entrevistador-con-ia)
5. [Cómo el Prototipo 3 modificó a los Prototipos 1 y 2](#5-cómo-el-prototipo-3-modificó-a-los-prototipos-1-y-2)
6. [Técnicas y patrones de diseño usados](#6-técnicas-y-patrones-de-diseño-usados)
7. [Acrónimos rápidos](#7-acrónimos-rápidos)

---

## 1. Términos transversales (toda la plataforma)

| Término | Definición |
|---|---|
| **Monorepo** | Repositorio único que contiene todos los proyectos (.NET, React, scrapers, RAG, gateway). Una sola `docker-compose.yml` raíz orquesta todo. |
| **InterviewSimulator** | Nombre del producto. También nombre de una de las dos bases de datos SQL Server (la del scraping). |
| **Docker Compose** | Herramienta para definir y correr aplicaciones multi-contenedor. Aquí hay un compose raíz con servicios siempre activos + perfil `pipeline` opcional. |
| **Profile (Compose)** | Mecanismo de Docker Compose para que ciertos servicios (los workers de scraping/RAG) NO arranquen por defecto, solo con `--profile pipeline`. |
| **interview-network** | Red bridge de Docker que comunica todos los contenedores. El gateway tiene alias `backend` para que el frontend lo resuelva por DNS interno. |
| **Bind mount** | Montaje de volumen donde el contenedor lee/escribe directamente en una carpeta del host. `./data/qdrant/` es bind mount (640 MB de vectores). |
| **Volumen nombrado** | Volumen gestionado por Docker (`sqlserver_data`, `ollama_data`, `rabbitmq_data`). Persiste entre `down`/`up`, se pierde con `down -v`. |
| **YARP** | *Yet Another Reverse Proxy*. Reverse proxy de Microsoft basado en .NET. Aquí actúa como API Gateway. |
| **API Gateway** | Punto único de entrada al backend. Centraliza JWT, CORS, rate limiting y health checks. |
| **Rate limiting** | Límite de peticiones por unidad de tiempo. Aquí: 100/min global por IP, 20/min en `/api/auth/login`. |
| **Health check** | Endpoint que reporta si un servicio está vivo (`/health/live`) o listo para tráfico (`/health/ready`). |
| **CORS** | *Cross-Origin Resource Sharing*. Política de permisos entre orígenes diferentes. Centralizada en el gateway. |
| **JWT** | *JSON Web Token*. Token firmado HMAC-SHA256 que prueba la identidad del usuario. |
| **Refresh token** | Token de larga duración almacenado en BD (`RefreshTokens`) que permite renovar el JWT sin pedir login de nuevo. Rota en cada uso y se puede revocar. |
| **ClockSkew** | Tolerancia al desfase de reloj al validar el JWT. 0 en API, 30 s en gateway. |
| **BCrypt** | Algoritmo de hash de contraseñas. WorkFactor 11. |
| **Lockout** | Bloqueo temporal de cuenta tras N intentos fallidos. Aquí: 5 intentos, 30 min de bloqueo. |
| **DI (Dependency Injection)** | Patrón donde el framework inyecta dependencias en lugar de instanciarlas a mano. Configurado en `Extensions/ServiceExtensions.cs`. |
| **EF Core** | *Entity Framework Core*. ORM de .NET. Aquí maneja `UsersDbContext` (RW) y `ScrapingReadDbContext` (read-only). |
| **DbContext** | Sesión de EF Core con la BD. Encapsula `DbSet<Entidad>` y configuración de modelo. |
| **Middleware** | Componente del pipeline HTTP de ASP.NET Core. Aquí: `ExceptionHandlingMiddleware` y `AuditMiddleware`. |
| **FluentValidation** | Librería para validar DTOs declarativamente. Auto-registrada desde el assembly. |
| **`ApiResponseDto<T>`** | Envoltorio estándar de respuesta: `{ success, message, data, errors }`. Todos los endpoints lo usan. |
| **Serilog** | Librería de logging estructurado para .NET. |
| **Swagger / OpenAPI** | Documentación interactiva de la API en `/swagger` (modo dev). |
| **MassTransit** | Abstracción sobre brokers de mensajería (RabbitMQ aquí). Da `IPublishEndpoint` con tipado fuerte. |
| **RabbitMQ** | Message broker AMQP. Recibe los eventos de dominio (`EntrevistaIniciada`, etc.). |
| **`PublishSafeAsync`** | Wrapper que atrapa excepciones al publicar eventos para que la falla del broker no rompa el flujo principal. |
| **`NullPublishEndpoint`** | Stub que implementa `IPublishEndpoint` y no hace nada. Se registra cuando no hay RabbitMQ configurado. |
| **SharedContracts** | Proyecto separado con los `record` de eventos (`EntrevistaIniciada`, `RespuestaRecibida`, `SesionFinalizada`). |
| **Vite** | Bundler/dev server moderno usado por el frontend. Sirve en `:3000`, hace proxy `/api` → `:5240`. |
| **TailwindCSS v4** | Framework de utilidades CSS usado por el SPA. |
| **Vitest** | Framework de testing del frontend. 31 tests. |
| **xUnit** | Framework de testing de .NET. 101 tests del backend + tests de Scraping/RAG. |

---

## 2. Prototipo 1 — Entrevista Básica (CRUD de Usuarios + Sesión)

> Este prototipo cubre **autenticación, gestión de usuarios y la sesión donde ocurre la entrevista**. Es la "App Web" pura sin IA ni base de conocimiento.

### 2.1 Backend (`Interview_TT/Interview_Base/`)

| Término | Definición |
|---|---|
| **ASP.NET Core 8** | Framework web de .NET 8 sobre el que corre la API. |
| **Controller** | Clase que expone endpoints HTTP. Aquí: `AuthController`, `UsersController`, `AuditController`, `InterviewController`, `QuestionsController` (legacy). |
| **Service** | Capa de lógica de negocio. Ej: `AuthService`, `UserService`, `AuditService`. |
| **Repository** | Capa de acceso a datos sobre EF Core. Aquí: `UserRepository`, `AuditRepository`. |
| **DTO** | *Data Transfer Object*. Objetos planos que se serializan al cliente. Carpetas `DTOs/Auth`, `DTOs/User`, `DTOs/Common`. |
| **Validator** | Clase de FluentValidation que valida un DTO específico. |
| **`UsersDbContext`** | DbContext principal. Mapea `Roles`, `Usuarios`, `RefreshTokens`, `LoginAttempts`, `AuditLogs`, `InterviewSessions`, `InterviewMessages`. |
| **`Usuarios`** | Tabla de usuarios. Identificadores en español (`Nombre`, `Email`, `PasswordHash`, `RolId`, `Activo`, `Bloqueado`, `IntentosLogin`, `FechaCreacion`). |
| **`Roles`** | Tabla con dos roles seed: `Admin` y `User`. |
| **`vw_UsuariosActivos`** | Vista SQL que une `Usuarios` con `Roles` filtrando los activos. |
| **`AuditLogs`** | Tabla que registra cada acción sensible (entidad, acción, valores anteriores/nuevos). |
| **`AuditMiddleware`** | Middleware HTTP que escribe en `AuditLogs` (método, path, usuario, IP, duración). |
| **`ExceptionHandlingMiddleware`** | Middleware HTTP que captura excepciones no atrapadas y devuelve `ApiResponseDto` con código 500. |
| **`JwtHelper`** | Helper que emite y firma los JWT con la clave simétrica del `.env`. |
| **`LoginAttempts`** | Tabla que registra cada intento de login (exitoso o no), IP y mensaje. Base del lockout. |
| **`RefreshTokens`** | Tabla de tokens de refresco con expiración, IP, UserAgent y bandera `Revocado`. |
| **Lockout policy** | Configurable: `Security:MaxLoginAttempts=5`, `Security:LockoutDurationMinutes=30`. |
| **`InterviewSessions`** | Tabla de sesiones de entrevista. Campos clave: `Id`, `UsuarioId`, `TipoEntrevista`, `Tecnologia`, `Nivel`, `Estado` (`EnCurso`/`Finalizada`), `SystemPrompt`, `ContextoRecuperado`, `EvaluacionJson`, `DuracionMinutos`. |
| **`InterviewMessages`** | Tabla de mensajes de cada sesión. Campos clave: `SessionId`, `Rol` (`system`/`entrevistador`/`candidato`), `Contenido`, `Orden`. |
| **`Orden`** | Entero secuencial dentro de una sesión. `0` siempre es el system prompt. |

### 2.2 Frontend (`Interview_TT/users-web/`)

| Término | Definición |
|---|---|
| **React 19** | Versión actual de la librería UI. |
| **SPA** | *Single Page Application*. Una sola carga de HTML; el ruteo lo maneja React Router en el cliente. |
| **`AuthContext`** | Context global de React que mantiene `user`, `accessToken`, `refreshToken`. |
| **Axios interceptor** | Interceptor en `services/api.js` que detecta 401, llama a `/api/auth/refresh` y reintenta la petición original. |
| **`ProtectedRoute`** | Componente guard que redirige a `/login` si no hay sesión y verifica el rol requerido. |
| **`SmartRedirect`** | Componente que envía a `/dashboard` si el usuario es admin o a `/interview/setup` si es usuario normal. |
| **`MainLayout` / `Navbar`** | Layout y barra de navegación. Items distintos según rol. |
| **Dashboard / Users / UserDetail / UserCreate / UserEdit** | Pantallas del CRUD de usuarios para admin. |
| **Profile** | Vista del usuario autenticado con sus datos. |
| **`InterviewSetup`** | Pantalla previa a la entrevista: el usuario elige perfil, nivel, tecnologías. Dispara `configureInterview`. |
| **`InterviewChat`** | Pantalla del chat en tiempo real con el entrevistador IA. |
| **`InterviewResults`** | Pantalla de evaluación final con puntuaciones y recomendación. |
| **`InterviewHistory`** | Lista paginada de entrevistas previas del usuario. |
| **Spinner / Modal / Pagination** | Componentes UI reutilizables en `components/UI/`. |

### 2.3 Endpoints REST del prototipo 1

| Endpoint | Método | Descripción |
|---|---|---|
| `/api/auth/register` | POST | Registro de usuario |
| `/api/auth/login` | POST | Login con email + password (rate-limited 20/min) |
| `/api/auth/refresh` | POST | Renueva el JWT con un refresh token |
| `/api/auth/logout` | POST | Revoca el refresh token |
| `/api/users` | GET/POST | Lista paginada / crear (admin) |
| `/api/users/{id}` | GET/PUT/DELETE | Detalle / editar / borrar (admin) |
| `/api/audit` | GET | Consultar logs de auditoría (admin) |

---

## 3. Prototipo 2 — Scraping + RAG (pipeline de datos)

> Este prototipo es **independiente**: extrae preguntas de la web, las procesa y las indexa en un vector store. Corre **bajo demanda** con `--profile pipeline` y nunca se dispara desde la entrevista.

### 3.1 Scraping (`Scraping_module/src/InterviewSimulator.Scraping.*`)

| Término | Definición |
|---|---|
| **Web Scraping** | Extracción automatizada de contenido HTML de sitios web. |
| **HtmlAgilityPack** | Librería .NET para parsear HTML con XPath/Linq. |
| **`BaseScraper`** | Clase abstracta de la que heredan los 30+ scrapers concretos. Define el método `ScrapeAsync()` y la infraestructura común. |
| **`ScrapingOrchestrator`** | Coordinador que itera sobre los scrapers habilitados, ejecuta cada uno y consolida resultados. |
| **`ScrapingDbContext`** | DbContext del módulo de scraping. Apunta a la BD `InterviewSimulator`. |
| **Rate limit (scraping)** | Delay configurable entre requests para no abusar de los sitios. |
| **User-Agent rotation** | Rota UAs de un pool para evitar bloqueos por fingerprint del cliente. |
| **Detección de idioma** | Filtra texto por idioma. Política: aceptar `es` y `en`, rechazar `pt`. |
| **SHA-256 fingerprint** | Hash del texto normalizado de cada pregunta. Sirve para detectar duplicados. |
| **`HashFingerprint`** | Columna en `ScrapedQuestions` con ese hash. |
| **Dedup** | Deduplicación. Si el `HashFingerprint` ya existe, la pregunta se marca `IsDuplicate=1`. |
| **`ScrapedSources`** | Tabla con las fuentes (nombre, URL, tipo, frecuencia). |
| **`ScrapedQuestions`** | Tabla con las preguntas extraídas: texto, categoría (INT), dificultad (INT), tags, tecnología, fingerprint, `IsActive`, `IsDuplicate`. |
| **`ScrapedDocuments`** | Tabla con documentos largos (artículos, guías): título, contenido, categoría, tags, tecnología, conteo de palabras, `ChunkIndex`. |
| **`ScrapingJobs`** | Tabla con el log de ejecuciones del scraper (tiempos, conteos, errores). |
| **Classifier** | Proyecto `InterviewSimulator.Scraping.Classifier`. Clasifica automáticamente la categoría y dificultad de cada pregunta. |
| **`ScrapingSettings`** | Configuración con scrapers habilitados, rate limit, cron (`0 3 * * *` cuando se programa). |
| **`CatalogReconciliation`** | Filtros post-clasificación (`IncludeTechnologies`/`ExcludeTechnologies`) para limitar qué tecnologías procesa el worker. |
| **`CatalogReconciler`** | Componente que al final del scraping hace un UPDATE cross-DB en `UsersDB.Technologies` marcando `IsScraped=1, LastScrapedAt=GETUTCDATE()` por cada tech vista. |
| **Sitios scrapeados** | LeetCode, HackerRank, Glassdoor, Indeed, Stack Overflow, dev.to, Medium, etc. (30+). |

### 3.2 RAG (`Scraping_module/src/InterviewSimulator.RAG.*`)

| Término | Definición |
|---|---|
| **RAG** | *Retrieval-Augmented Generation*. Patrón en el que un LLM recibe contexto recuperado de una base de conocimiento para fundamentar su respuesta. |
| **Pipeline RAG** | Flujo: limpieza → chunking → embeddings → upsert en vector store. |
| **`HtmlTextCleaner`** | Limpia HTML (tags, scripts), normaliza whitespace y deja texto puro. |
| **Chunking** | Trocear texto en fragmentos digeribles para el modelo de embeddings. |
| **`InterviewQuestionChunker`** | Chunker especializado en formato Q&A: cada par pregunta-respuesta es un chunk. |
| **`RecursiveTextChunker`** | Chunker para documentos largos. Target ~750 tokens por chunk. |
| **Smart Chunker Router** | Lógica que enruta cada texto al chunker adecuado según su forma (Q&A vs documento). |
| **Metadata enrichment** | Agregar al chunk metadatos (`category`, `tags`, `difficulty_level`, `source_name`, `technology`). |
| **Embedding** | Vector denso de números reales que representa el significado semántico de un texto. |
| **`nomic-embed-text`** | Modelo open-source de embeddings de Nomic. Aquí se sirve por Ollama. **768 dimensiones**. |
| **OpenAI-compatible shim** | Endpoint `http://ollama:11434/v1` que Ollama expone imitando la API de OpenAI. Permite usar SDKs de OpenAI sin cambios. |
| **`InterviewSimulator.RAG.Embedding`** | Proyecto cliente que llama al shim para generar embeddings. |
| **Vector store** | Base de datos especializada en buscar por similitud vectorial. Aquí: **Qdrant**. |
| **Qdrant** | Vector DB open-source escrita en Rust. Expone REST `:6333` y gRPC `:6334`. |
| **Colección** | Equivalente a una "tabla" en Qdrant. Aquí: `interview_questions`. |
| **Cosine similarity** | Métrica de similitud entre vectores (coseno del ángulo). La métrica de la colección. |
| **Upsert** | Insertar o actualizar un punto en Qdrant. |
| **Punto (point)** | Registro en Qdrant: `id` + vector + payload (metadatos). |
| **Payload** | Metadatos JSON adjuntos al vector: `text`, `question_text`, `category`, `difficulty_level`, `source_name`, `tags`. |
| **Polly** | Librería .NET de resiliencia. Aquí da retry y circuit breaker a las llamadas a Ollama. |
| **Circuit breaker** | Patrón que abre el circuito (deja de llamar) tras N fallos consecutivos para no saturar al servicio caído. |
| **`ProcessingStatuses`** | Tabla que rastrea por pregunta el estado del pipeline RAG (pendiente, procesado, error). |
| **`RagPipeline` settings** | Configuración: tamaño de chunk, batch size, umbral de similitud. |

### 3.3 Datos producidos (estado actual)

| Recurso | Cantidad |
|---|---|
| Vectores en Qdrant (`interview_questions`) | 29,371 |
| Preguntas en `ScrapedQuestions` | 3,743 |
| Documentos en `ScrapedDocuments` | 21,189 |
| Tecnologías únicas detectadas | 47 |
| Tamaño en disco (`./data/qdrant/`) | ~640 MB |
| Preguntas conductuales seed (`BehavioralQuestions`) | 50 |

---

## 4. Prototipo 3 — LLM (entrevistador con IA)

> Este prototipo añade el **LLM como entrevistador** y conecta los Prototipos 1 y 2: usa los datos del RAG para fundamentar preguntas y persiste todo en las tablas del Prototipo 1.

### 4.1 Modelos y servidor de inferencia

| Término | Definición |
|---|---|
| **LLM** | *Large Language Model*. Modelo de lenguaje generativo. |
| **Ollama** | Servidor local de inferencia de LLMs open-source. Corre en `:11434`. |
| **`qwen2.5:7b`** | Modelo de chat por defecto. 7B parámetros. Buen instruction-following en español. |
| **`llama3.1:8b` / `gemma2:9b`** | Alternativas drop-in cambiando `OLLAMA_CHAT_MODEL` en `.env`. |
| **Cold start** | Primera llamada tras arrancar Ollama: 60+ s mientras el modelo carga en VRAM. Por eso los timeouts son 120 s. |
| **`num_ctx`** | Tamaño de la ventana de contexto en tokens. Aquí: **16384** (default Ollama es 2048, insuficiente). |
| **Temperature** | Aleatoriedad del muestreo. Chat 0.7, evaluación 0.3, reranker 0.0 (determinista). |
| **Max tokens** | Tope de tokens generados. Chat 1024, evaluación 2048, reranker 512. |
| **`OllamaClient`** | Cliente HTTP de Ollama (`POST /api/chat`). Timeout 120 s. |
| **`OllamaRequest`** | DTO con `Model`, `Messages`, `Options`. Campos `nullable` para permitir override por env var. |
| **`OllamaOptions`** | Sub-DTO con `Temperature?`, `MaxTokens?`, `NumCtx?`. Nullables por la misma razón. |

### 4.2 Recuperación de contexto (búsqueda en Qdrant)

| Término | Definición |
|---|---|
| **`QdrantSearchClient`** | Cliente HTTP a Qdrant. Usa la API **Scroll** con filtros. |
| **Filtro `must`** | Cláusula AND obligatoria: `category=Technical`, `difficulty_level=<nivel>`. |
| **Filtro `should`** | Cláusula OR: cualquiera de las tecnologías seleccionadas. Soporta varias techs en un solo perfil. |
| **Over-fetch** | Pedir más de lo necesario y luego mezclar. Aquí 4× el target final. |
| **Shuffle** | `OrderBy(Random.Shared.Next()).Take(limit)` sobre el pool. Da variedad entre entrevistas con el mismo perfil. |
| **`topK`** | Cantidad final de chunks técnicos en el prompt. Default 10. |
| **`PoolMultiplier`** | Multiplicador del pool de candidatos para el reranker. Default 4 (40 candidatos para topK=10). |

### 4.3 Reranking con LLM

| Término | Definición |
|---|---|
| **Reranking** | Reordenamiento posterior a la recuperación, usando un modelo más capaz, para que los top-K finales sean más relevantes. |
| **`IChunkReranker`** | Interfaz abstracta del reranker. |
| **`LlmReranker`** | Implementación concreta. Llama a Ollama con `temperature=0.0` para ranking 1-based JSON-style sobre los 40 candidatos. |
| **Degradación** | Si el reranker falla (Ollama caído, JSON inválido), cae al orden original de Qdrant. **Nunca rompe la entrevista.** |
| **`Interview:Reranking:Enabled`** | Flag de configuración (default `true`). |
| **`Interview:Reranking:MaxChunkChars`** | Tope de caracteres por chunk al rerankear (default 300). Acota el tamaño del prompt del reranker. |
| **Costo añadido** | ~1 llamada extra a Ollama por configuración de entrevista (~5-10 s). |

### 4.4 Banco de preguntas conductuales

| Término | Definición |
|---|---|
| **`BehavioralQuestions`** | Tabla SQL con 50 preguntas conductuales seed. |
| **`BehavioralQuestionProvider`** | Servicio que devuelve 5 conductuales **muestreadas estratificadamente al azar**: 1 random por categoría (`EF.Functions.Random()`) → mezcla → toma 5. |
| **Categoría conductual** | Liderazgo, Trabajo en equipo, Adaptabilidad, etc. |
| **Competency** | Competencia que la pregunta evalúa. |
| **`EvaluationCriteria`** | JSON con criterios STAR (*Situation, Task, Action, Result*) para juzgar la respuesta. |
| **`RedFlags`** | JSON con señales de alerta a vigilar en la respuesta. |
| **STAR** | Marco de respuesta narrativa: Situación → Tarea → Acción → Resultado. |

### 4.5 Catálogo de perfiles IT (Fases 1-4, abril 2026)

| Término | Definición |
|---|---|
| **`ITArea`** | Área (9 totales): Frontend, Backend, Mobile, Data, DevOps, etc. |
| **`ITProfile`** | Perfil concreto (25 totales): "Frontend Developer React", "Data Engineer", etc. |
| **`Technology`** | Tecnología/stack (React, Node, Postgres, Kafka, …). |
| **`ProfileTechnology`** | Tabla M:N entre perfiles y tecnologías. |
| **`ProfileLevel`** | Nivel ofrecido por el perfil (Junior / Mid / Senior). |
| **`ProfileCertification`** | Certificación asociada al perfil. |
| **`ITProfileSeederHostedService`** | `IHostedService` que siembra el catálogo al arrancar la API. |
| **`Technologies.IsScraped` / `LastScrapedAt`** | Banderas que el `CatalogReconciler` actualiza tras una corrida de scraping. |
| **`/api/technologies/scraping-status`** | Endpoint `[Authorize(Roles = "Admin")]` que reporta cobertura: cuántos documentos hay por tecnología. |

### 4.6 Construcción del prompt y orquestación

| Término | Definición |
|---|---|
| **System prompt** | Mensaje inicial con rol, reglas y contexto. Aquí se construye dinámicamente y pesa ~7-8K tokens. |
| **`Prompts/system-interview.txt`** | Recurso embebido con el template base del system prompt. |
| **`BuildSystemPromptForProfile`** | Método que enriquece el template con perfil + nivel + 10 técnicos rerankeados + 5 conductuales aleatorios. |
| **Pregunta cruzada** | Instrucción que se inyecta solo si el stack tiene ≥2 tecnologías: pide preguntas que combinen ambas. |
| **Kickoff message** | User-message sintético `"Hola, estoy listo/a para empezar la entrevista."` que **NO se persiste**. Evita que el LLM colapse a modo "asistente genérico" en la primera generación. |
| **Opener (T1)** | Primera respuesta del entrevistador: warm-up conversacional. |
| **Forced injection** | Anexar al final del system prompt una "instrucción prioritaria" para forzar el tipo de pregunta del turno. **Va anexada al system, NO como trailing system separado** (eso causaba EOS inmediato en Llama 3.1). |
| **`ForcedBehavioralSchedule`** | `Dictionary<int, int>` con `{ turno → índice del conductual a usar }` (T2-T6). |
| **`ForcedTechnicalTurns`** | `HashSet<int>` con los turnos técnicos forzados (T7-T11). En estos turnos solo se le dice "tema NUEVO, no repitas" — Qwen elige libremente del pool de 10. |
| **`TurnoCierreObligatorio`** | Constante `12`. Turno donde se fuerza `[FIN_ENTREVISTA]`. |
| **Schedule en bloques** | Estructura: T1 opener · T2-T6 conductual · T7-T11 técnica · T12 cierre. **No se intercala** porque LLMs 7-8B se quedan en loop si hay alternancia. |
| **`SendMessageAsync`** | Método principal del chat. Persiste el mensaje del candidato, inyecta forced según turno, llama a Ollama con retry escalonado, detecta cierre, persiste respuesta. |
| **`ConfigureInterviewAsync`** | Método del setup. Hace recuperación + reranking + arma prompt + genera opener (T1). |
| **Retry escalonado** | 3 intentos con degradación: (1) input completo, (2) sin forced injection, (3) historial recortado a últimos 6 mensajes. |
| **`DeleteMessageByOrdenAsync`** | Si los 3 retries fallan, borra el mensaje del candidato persistido para permitir reenvío sin duplicado. |

### 4.7 Detección de cierre (3 capas)

| Término | Definición |
|---|---|
| **Marcador `[FIN_ENTREVISTA]`** | Token textual que el LLM debe emitir para cerrar la entrevista. |
| **Regex tolerante** | `[\[\(\*"']{0,3}\s*FIN[_\s]+ENTREVISTA\s*[\]\)\*"']{0,3}` — captura variantes como `(Fin_Entrevista)`, `**FIN_ENTREVISTA**`, `[Fin Entrevista]`, etc. |
| **`LooksLikeFarewell`** | Auto-marker. Si la respuesta tiene ≥2 señales de despedida (`"agradecerte por tu tiempo"`, `"ha sido un placer"`, etc.) y no termina con pregunta abierta, se cierra del lado servidor. |
| **Botón "Finalizar"** | Acción manual del usuario en la UI. Llama directamente a `EndInterviewAsync`. |

### 4.8 Evaluación final

| Término | Definición |
|---|---|
| **`EndInterviewAsync`** | Método que evalúa la entrevista. Idempotente: si ya está `Finalizada`, devuelve la evaluación existente. |
| **Prompt de evaluación** | `BuildEvaluationPrompt` envía el historial completo pidiendo JSON estructurado. |
| **`EvaluacionJson`** | JSON persistido en `InterviewSessions` con: `puntuacionGeneral` (0-100), `nivelEvaluado`, `competencias[]` (1-5 c/u), `resumenGeneral`, `fortalezas[]`, `areasDeMejora[]`, `recomendacion`. |
| **Recomendación** | `"Apto"` / `"Con reservas"` / `"No apto"`. |
| **3 retries de parseo** | Si el JSON no parsea, se reintenta hasta 3 veces. |
| **Fallback de evaluación** | Si los 3 retries fallan, payload con `puntuacionGeneral: 0` y `recomendacion: "Con reservas"`. |

### 4.9 Eventos de dominio publicados

| Evento | Cuándo se emite | Datos |
|---|---|---|
| `EntrevistaIniciada` | Al crear la sesión | `SessionId, UserId, Tipo, Tecnologia, Nivel, Timestamp` |
| `RespuestaRecibida` | Al recibir mensaje del candidato | `SessionId, UserId, MensajeId, Orden, Contenido, Timestamp` |
| `SesionFinalizada` | Al evaluar la entrevista | `SessionId, UserId, EvaluacionJson, DuracionSegundos, TotalMensajes, Timestamp` |

### 4.10 Endpoints del prototipo 3

| Endpoint | Método | Descripción |
|---|---|---|
| `/api/interviews/configure` | POST | **Flujo principal.** Recibe `{ profileId, level, selectedTechnologyIds[] }` y arranca la sesión. |
| `/api/interviews` | POST | Legacy `StartInterviewAsync` (mantenido por compatibilidad). |
| `/api/interviews/{id}/messages` | POST | Envía un mensaje del candidato → respuesta del entrevistador. |
| `/api/interviews/{id}/end` | POST | Cierra y evalúa la sesión. Timeout 5 min. |
| `/api/interviews/{id}` | GET | Detalle + historial de mensajes. |
| `/api/interviews/history` | GET | Historial paginado del usuario. |
| `/api/interviews/technologies` | GET | Tecnologías disponibles (alimenta el dropdown del setup). |
| `/api/technologies/scraping-status` | GET | (Admin) Cobertura de scraping por tecnología. |

---

## 5. Cómo el Prototipo 3 modificó a los Prototipos 1 y 2

> El LLM no es un módulo aislado — su integración exigió cambios concretos en los otros dos prototipos.

### 5.1 Modificaciones al Prototipo 1 (Entrevista Básica)

| Cambio | Antes | Después |
|---|---|---|
| **Esquema de BD** | Solo `Usuarios`, `Roles`, `RefreshTokens`, `LoginAttempts`, `AuditLogs`. | Se añadieron `InterviewSessions` e `InterviewMessages` con campos para soportar IA: `SystemPrompt`, `ContextoRecuperado`, `EvaluacionJson`. |
| **Banco de preguntas** | Bank estático en código (`QuestionBank.cs`, servido por `QuestionsController`). | Marcado como **legacy**. La fuente real son Qdrant (técnicas) + `BehavioralQuestions` (conductuales). |
| **Catálogo de IT** | Inexistente. El usuario tipeaba la tecnología como string libre. | Catálogo formal: `ITArea`, `ITProfile`, `Technology`, `ProfileTechnology`, `ProfileLevel`, `ProfileCertification` + `ITProfileSeederHostedService` que siembra al arrancar. |
| **Endpoint principal de inicio** | `POST /api/interviews` con tecnología/nivel sueltos. | `POST /api/interviews/configure` con `{ profileId, level, selectedTechnologyIds[] }`. El antiguo se mantiene por compatibilidad. |
| **Capa de servicios** | Solo `AuthService`, `UserService`, `AuditService`. | Se añadieron `InterviewService`, `InterviewSessionStore`, `OllamaClient`, `QdrantSearchClient`, `LlmReranker`, `BehavioralQuestionProvider`, `ProfileService`, `TechnologyService`. |
| **Mensajería** | No había. | `MassTransit` + `RabbitMQ` + `SharedContracts` para publicar `EntrevistaIniciada` / `RespuestaRecibida` / `SesionFinalizada`. Con stub `NullPublishEndpoint` si el broker no está disponible. |
| **Transacciones EF** | No se requerían transacciones manuales. | `CreateWithTechnologiesAsync` requiere transacción atómica. Como `EnableRetryOnFailure` está activo, se usa `_context.Database.CreateExecutionStrategy().ExecuteAsync(...)`. |
| **Frontend** | Login, CRUD de usuarios, perfil. | Se añadieron `InterviewSetup`, `InterviewChat`, `InterviewResults`, `InterviewHistory`. |
| **Timeouts del cliente** | Default Axios. | `startInterview` / `configureInterview` / `sendMessage` → 120 s; `endInterview` → 300 s. |
| **Gateway** | Default YARP timeouts. | `HttpRequest.ActivityTimeout = 5min` en el cluster `interview-api` para que `/end` no devuelva 504. |
| **Health checks** | SQL Server, RabbitMQ. | + Ollama (`/api/tags`), + Qdrant (`/readyz`). |
| **Variables de entorno** | `SA_PASSWORD`, `JWT_*`, `SECURITY_*`. | + `OLLAMA_CHAT_MODEL`, `OLLAMA_EMBED_MODEL`, `OLLAMA_NUM_CTX`, `RABBITMQ_*`. |

### 5.2 Modificaciones al Prototipo 2 (Scraping + RAG)

| Cambio | Antes | Después |
|---|---|---|
| **Embeddings** | Originalmente OpenAI (`text-embedding-3`, 1536 dims). | Migrado a **Ollama OpenAI-compatible shim** + `nomic-embed-text` (768 dims). **No se requiere `OPENAI_API_KEY`.** Costo: 0 USD. |
| **Worker awareness del catálogo** | El scraping era ciego al catálogo. | `ScrapingSettings.CatalogReconciliation` (`IncludeTechnologies` / `ExcludeTechnologies`) + `CatalogReconciler` que al final hace UPDATE cross-DB en `UsersDB.Technologies` (`IsScraped=1`, `LastScrapedAt=GETUTCDATE()`). |
| **Conexión cross-DB** | El scraping solo usaba `InterviewSimulator`. | `ConnectionStrings__UsersConnection` cableada en `docker-compose.yml` para que el reconciler pueda escribir en `UsersDB.Technologies`. |
| **Trigger de ejecución** | Workers iniciaban siempre. | Profile `pipeline`: workers solo arrancan con `--profile pipeline`. La entrevista nunca dispara scraping. |
| **Acceso del backend** | El backend NO leía Qdrant/Scraping. | `Interview_Base` consume Qdrant (vía `QdrantSearchClient`) y `BehavioralQuestions` (vía `ScrapingReadDbContext` read-only). |

### 5.3 Modificaciones del propio prototipo 3 a lo largo del tiempo

| Cambio | Motivo |
|---|---|
| Llama 3.1 8B → **Qwen 2.5 7B** | Llama tenía instruction-following inconsistente, eco-leak y EOS prematuro con prompts largos. Qwen es mejor en español y respeta reglas. |
| `OllamaRequest.Model` no-nullable → **nullable** | Con default literal `"llama3.1:8b"`, el `??=` nunca disparaba y `OLLAMA_CHAT_MODEL` se ignoraba silenciosamente. Mismo cambio aplicado a `Temperature?`, `MaxTokens?`, `NumCtx?`. |
| `num_ctx=2048` (default) → **`num_ctx=16384`** | Con 2048, el system prompt (~7-8K tokens) se truncaba silenciosamente y el LLM "olvidaba" sus reglas. |
| Trailing system message → **forced injection anexado al system principal** | El trailing system rompía el chat template y disparaba EOS inmediato (`evalTokens=1`). |
| Schedule intercalado → **Schedule en bloques** | Intercalando, el LLM se quedaba en loop repitiendo las 5 conductuales cíclicamente. |
| Retry simple → **Retry escalonado de 3 intentos** + `DeleteMessageByOrdenAsync` | Las respuestas vacías de Ollama se persistían como burbujas vacías y el usuario reintentaba con "?", basureando la BD. |
| Sin reranker → **`LlmReranker`** (abril 2026) | Qdrant scroll devuelve por orden interno, no por relevancia al perfil. El reranker mejora la calidad de los top-10. |
| Marcador estricto `[FIN_ENTREVISTA]` → **regex tolerante + `LooksLikeFarewell` + botón manual** | El LLM emitía variantes (`(Fin_Entrevista)`, `**FIN_ENTREVISTA**`, despedidas naturales sin marcador). |

---

## 6. Técnicas y patrones de diseño usados

### 6.1 Arquitectura

| Técnica | Dónde |
|---|---|
| **Microservicios** | Gateway + API + Workers + Infra (SQL/Qdrant/Ollama/RabbitMQ) en contenedores separados. |
| **API Gateway pattern** | YARP centraliza JWT, CORS, rate limiting, health. |
| **Reverse proxy** | Nginx (frontend) y YARP (backend). |
| **Layered architecture** | Controllers → Services → Repositories → DbContext. |
| **Event-driven (light)** | Eventos vía RabbitMQ + MassTransit. |
| **Profile-based deployment** | Compose `--profile pipeline` para workers on-demand. |

### 6.2 Patrones de software

| Patrón | Aplicación |
|---|---|
| **Repository** | `UserRepository`, `AuditRepository`. |
| **Service Layer** | `AuthService`, `InterviewService`, etc. |
| **DTO** | Aislar la API de las entidades EF. |
| **Strategy** | `IChunkReranker` con implementación `LlmReranker` (futuro: ONNX/cohere). |
| **Null Object** | `NullPublishEndpoint` cuando no hay RabbitMQ. |
| **Hosted Service** | `ITProfileSeederHostedService` (seed al arrancar), Workers de scraping/RAG. |
| **Idempotencia** | `EndInterviewAsync` retorna evaluación existente si la sesión ya está finalizada. |
| **Defensa en profundidad** | Timeouts replicados en frontend y gateway, regex tolerante + auto-marker + botón manual. |
| **Graceful degradation** | Reranker → orden original; RabbitMQ ausente → `NullPublishEndpoint`. |

### 6.3 Resiliencia

| Técnica | Dónde |
|---|---|
| **Polly retry + circuit breaker** | Llamadas a Ollama desde RAG. |
| **EF retry on failure** | `UsersDbContext` con `EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: 5s)`. |
| **`ExecutionStrategy.ExecuteAsync`** | Para envolver transacciones manuales bajo `EnableRetryOnFailure`. |
| **Retry escalonado** | 3 intentos con degradación de input en `SendMessageAsync`. |
| **Health checks tagueados** | `ready` / `live` para distinguir liveness y readiness probes. |

### 6.4 Seguridad

| Técnica | Aplicación |
|---|---|
| **JWT Bearer + refresh tokens rotativos** | Auth principal, con revocación. |
| **BCrypt WorkFactor 11** | Hash de passwords. |
| **Lockout (5 intentos / 30 min)** | Protección contra brute-force. |
| **Rate limiting** | 100/min global, 20/min en login. |
| **Audit log** | `AuditLogs` + `AuditMiddleware`. |
| **CORS centralizado** | En el gateway. |
| **Roles** | `Admin` / `User` con `[Authorize(Roles = "Admin")]` donde aplica. |

### 6.5 IA / RAG

| Técnica | Aplicación |
|---|---|
| **Retrieval (Qdrant Scroll + filtros)** | `must` (category/difficulty) + `should` (techs OR). |
| **Over-fetch + shuffle** | 4× target, luego `Random.Shared.Next()` para variedad. |
| **LLM-as-reranker** | Una llamada extra a Ollama con `temperature=0.0` reordena los 40 candidatos. |
| **Stratified random sampling** | Conductuales: 1 random por categoría (`EF.Functions.Random()`) → mezcla → 5. |
| **Prompt engineering** | Reglas explícitas, anti-eco-leak, anti-cierre-prematuro, instrucciones de cross-tech. |
| **Server-side schedule** | Forzar el tipo de pregunta por turno (LLMs 7-8B no respetan cuotas numéricas solo por prompt). |
| **Forced injection en system principal** | Anexar instrucciones al final del system, no como trailing system. |
| **Closure detection multi-capa** | Regex tolerante + auto-marker semántico + botón manual. |
| **Idempotent end** | Evita re-evaluar y duplicar costos. |
| **Fallback de evaluación** | JSON inválido tras 3 retries → payload neutro `"Con reservas"`. |
| **Kickoff message no-persistido** | Patrón ChatGPT/Claude para evitar opener tipo asistente genérico. |

### 6.6 Datos

| Técnica | Aplicación |
|---|---|
| **Web scraping + dedup por hash** | SHA-256 del texto normalizado en `ScrapedQuestions.HashFingerprint`. |
| **Chunking (Q&A vs recursivo)** | `InterviewQuestionChunker` para Q&A, `RecursiveTextChunker` para docs (~750 tokens). |
| **Embeddings open-source** | `nomic-embed-text` 768 dims vía Ollama (sin OpenAI). |
| **Vector store separado** | Qdrant como bind mount para portabilidad. |
| **Read-only DbContext** | `ScrapingReadDbContext` para que el backend no toque las tablas de scraping en escritura. |
| **Init script idempotente** | `init-all-databases.sql` con `IF NOT EXISTS` (porque `EnsureCreated` no crea tablas si la DB ya existe). |
| **Catalog reconciliation** | UPDATE cross-DB para que el backend sepa qué techs ya tienen datos. |

---

## 7. Acrónimos rápidos

| Acrónimo | Significado |
|---|---|
| **API** | Application Programming Interface |
| **AMQP** | Advanced Message Queuing Protocol (RabbitMQ) |
| **CORS** | Cross-Origin Resource Sharing |
| **CRUD** | Create, Read, Update, Delete |
| **DI** | Dependency Injection |
| **DTO** | Data Transfer Object |
| **EOS** | End-Of-Sequence (token de fin de generación del LLM) |
| **EF** | Entity Framework (Core) |
| **GUID** | Globally Unique Identifier |
| **HMAC** | Hash-based Message Authentication Code |
| **HTTP** | HyperText Transfer Protocol |
| **IA** | Inteligencia Artificial |
| **JWT** | JSON Web Token |
| **LLM** | Large Language Model |
| **ORM** | Object-Relational Mapping |
| **RAG** | Retrieval-Augmented Generation |
| **REST** | Representational State Transfer |
| **SHA** | Secure Hash Algorithm |
| **SPA** | Single Page Application |
| **SQL** | Structured Query Language |
| **STAR** | Situation, Task, Action, Result |
| **UA** | User-Agent |
| **VRAM** | Video RAM (memoria de la GPU) |
| **YARP** | Yet Another Reverse Proxy |

---

> **Mantenimiento del documento:** Si añades terminología nueva, ubicarla en su prototipo correspondiente (1 / 2 / 3) o en transversales. Si una decisión de diseño cambia, actualizar la sección 5 ("Cómo el Prototipo 3 modificó…").
