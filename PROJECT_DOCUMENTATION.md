# InterviewSimulator — Documentación Completa del Proyecto

> **Última actualización:** Abril 2026  
> **Stack principal:** .NET 8 · React 19 · SQL Server 2022 · Qdrant · Ollama (Qwen 2.5 7B) · Docker Compose · RabbitMQ

---

## Tabla de Contenidos

1. [Visión General](#1-visión-general)
2. [Arquitectura General](#2-arquitectura-general)
3. [Infraestructura Docker](#3-infraestructura-docker)
4. [API Gateway (YARP)](#4-api-gateway-yarp)
5. [Interview API (Backend .NET 8)](#5-interview-api-backend-net-8)
6. [Frontend (React 19 + Vite)](#6-frontend-react-19--vite)
7. [Módulo de Scraping](#7-módulo-de-scraping)
8. [Módulo RAG](#8-módulo-rag)
9. [Bases de Datos](#9-bases-de-datos)
10. [Flujo de Entrevista con IA](#10-flujo-de-entrevista-con-ia)
11. [Sistema de Evaluación](#11-sistema-de-evaluación)
12. [Autenticación y Seguridad](#12-autenticación-y-seguridad)
13. [Mensajería (RabbitMQ + MassTransit)](#13-mensajería-rabbitmq--masstransit)
14. [SharedContracts](#14-sharedcontracts)
15. [Health Checks](#15-health-checks)
16. [Configuración y Variables de Entorno](#16-configuración-y-variables-de-entorno)
17. [Comandos de Operación](#17-comandos-de-operación)
18. [Estado Actual de los Datos](#18-estado-actual-de-los-datos)
19. [Decisiones de Diseño y Problemas Resueltos](#19-decisiones-de-diseño-y-problemas-resueltos)

---

## 1. Visión General

InterviewSimulator es una plataforma de simulación de entrevistas técnicas con IA. El sistema:

1. **Scrapea** preguntas de entrevista de 30+ sitios web
2. **Procesa** las preguntas a través de un pipeline RAG (chunking, embeddings, vector store)
3. **Simula** entrevistas técnicas en tiempo real usando un LLM local (Qwen 2.5 7B vía Ollama, configurable)
4. **Evalúa** al candidato generando puntuaciones, fortalezas y áreas de mejora

El monorepo tiene dos módulos principales:

| Módulo | Ruta | Propósito |
|--------|------|-----------|
| **Interview_TT** | `Interview_TT/` | App full-stack (API + React SPA) para usuarios y entrevistas |
| **Scraping_module** | `Scraping_module/` | Pipeline de datos: scraping → RAG → Qdrant |

Además:
- `src/ApiGateway/` — YARP reverse proxy que unifica los endpoints
- `src/SharedContracts/` — Eventos compartidos entre servicios (MassTransit)
- `docker/` — Scripts SQL de inicialización

---

## 2. Arquitectura General

```
┌──────────────────────────────────────────────────────────────────────┐
│                        USUARIO (Browser)                            │
│                     http://localhost:3000                            │
└──────────────────────┬───────────────────────────────────────────────┘
                       │
            ┌──────────▼──────────┐
            │   Nginx (Frontend)  │  React 19 SPA
            │     Puerto 3000     │  Sirve estáticos + proxy /api/*
            └──────────┬──────────┘
                       │ /api/*
            ┌──────────▼──────────┐
            │   API Gateway       │  YARP Reverse Proxy
            │   Puerto 5000       │  JWT validation, CORS, Rate Limiting
            └──────────┬──────────┘
                       │
            ┌──────────▼──────────┐
            │  Interview API      │  ASP.NET Core 8
            │  Puerto 8080        │  Controllers → Services → Repos → EF Core
            └──┬──────┬──────┬────┘
               │      │      │
      ┌────────▼┐ ┌───▼───┐ ┌▼──────────┐
      │ Ollama  │ │Qdrant │ │ SQL Server│
      │ :11434  │ │ :6333 │ │  :1433    │
      │qwen2.5  │ │29,371 │ │ UsersDB + │
      │  :7b    │ │vectors│ │ Interview │
      │ +nomic  │ │       │ │ Simulator │
      │  embed  │ │       │ │           │
      └─────────┘ └───────┘ └───────────┘

    [Pipeline bajo demanda - perfil "pipeline"]
    ┌─────────────────┐     ┌──────────────────┐
    │ Scraping Worker  │────▶│   RAG Worker      │
    │ 30+ scrapers     │     │ Chunk → Embed →   │
    │ → SQL Server     │     │ Qdrant upsert     │
    └─────────────────┘     └──────────────────┘
```

### Flujo de datos completo

1. **Scraping Worker** extrae preguntas de 30+ sitios → almacena en SQL Server (`InterviewSimulator` DB)
2. **RAG Worker** lee preguntas de SQL → limpia HTML → chunking → genera embeddings (nomic-embed-text) → upsert en Qdrant
3. **Interview API** busca en Qdrant preguntas relevantes por tecnología/nivel → construye system prompt → Ollama genera respuestas
4. **Frontend** muestra la conversación en tiempo real y la evaluación final

---

## 3. Infraestructura Docker

### Archivo: `docker-compose.yml` (raíz del monorepo)

**Servicios de infraestructura (siempre activos):**

| Servicio | Imagen | Puerto | Propósito |
|----------|--------|--------|-----------|
| `sqlserver` | mcr.microsoft.com/mssql/server:2022-latest | 1433 | Base de datos principal |
| `sqlserver-init` | (mismo) | — | Ejecuta `init-all-databases.sql` una vez |
| `qdrant` | qdrant/qdrant:latest | 6333, 6334 | Vector database |
| `ollama` | ollama/ollama:latest | 11434 | LLM server local |
| `ollama-pull` | (mismo) | — | Descarga modelos al arrancar |
| `rabbitmq` | rabbitmq:3-management | 5672, 15672 | Message broker |

**Servicios de aplicación (siempre activos):**

| Servicio | Dockerfile | Puerto | Propósito |
|----------|-----------|--------|-----------|
| `interview-api` | `Interview_TT/Interview_Base/Dockerfile` | 5240→8080 | Backend API |
| `api-gateway` | `src/ApiGateway/Dockerfile` | 5000→8080 | YARP proxy |
| `frontend` | `Interview_TT/users-web/Dockerfile` | 3000→80 | React SPA + Nginx |

**Workers bajo demanda (perfil `pipeline`):**

| Servicio | Dockerfile | Perfil | Propósito |
|----------|-----------|--------|-----------|
| `scraping-worker` | `Scraping_module/.../Scraping.Worker/Dockerfile` | pipeline | Scraping de preguntas |
| `rag-worker` | `Scraping_module/.../RAG.Worker/Dockerfile` | pipeline | Procesamiento RAG |

Los workers **no se inician** con `docker compose up`. Solo se ejecutan con:
```bash
docker compose --profile pipeline up scraping-worker
docker compose --profile pipeline up rag-worker
```

### Volúmenes

- `sqlserver_data` — Datos de SQL Server (UsersDB + InterviewSimulator)
- `ollama_data` — Modelos descargados de Ollama
- `rabbitmq_data` — Estado de RabbitMQ
- `./data/qdrant` — Bind mount para datos de Qdrant (640MB, 29,371 vectores)

### Red

Todos los servicios están en `interview-network` (bridge). El API Gateway tiene alias `backend` para que Nginx del frontend haga `proxy_pass http://backend:8080/`.

---

## 4. API Gateway (YARP)

### Archivo: `src/ApiGateway/Program.cs`

Gateway basado en YARP (Yet Another Reverse Proxy) que centraliza:

**Funcionalidades:**
- **JWT Validation** — Mismo secreto que interview-api, valida tokens en rutas protegidas
- **CORS centralizado** — `AllowAnyOrigin`, `AllowAnyHeader`, `AllowAnyMethod`
- **Rate Limiting** — 100 req/min global por IP, 20 req/min para `/api/auth/login`
- **Health Checks** — Verifica interview-api, Qdrant, Ollama, SQL Server, RabbitMQ

**Rutas YARP** (definidas en `src/ApiGateway/appsettings.json`):

| Ruta | Cluster | Auth | Rate Limit |
|------|---------|------|------------|
| `/api/auth/login` | interview-api | No | auth-login (20/min) |
| `/api/auth/{**catch-all}` | interview-api | No | Global (100/min) |
| `/api/users/{**catch-all}` | interview-api | JWT requerido | Global |
| `/api/interviews/{**catch-all}` | interview-api | JWT requerido | Global |
| `/api/questions/{**catch-all}` | interview-api | JWT requerido | Global |
| `/api/audit/{**catch-all}` | interview-api | JWT requerido | Global |

**Health check activo** al cluster interview-api cada 30s en `/health`.

**Timeout extendido del cluster:** `HttpRequest.ActivityTimeout = 5 minutos` en el cluster `interview-api`. Necesario porque el endpoint `/end` (evaluación con LLM) puede tardar 1-3 minutos cuando el contexto es grande. Con el default de 100s del proxy, se devolvían 504 al frontend aunque el backend completara la evaluación correctamente.

---

## 5. Interview API (Backend .NET 8)

### Estructura de archivos

```
Interview_TT/Interview_Base/
├── Controllers/
│   ├── AuthController.cs          # Login, register, refresh, logout
│   ├── UsersController.cs         # CRUD usuarios (admin)
│   ├── AuditController.cs         # Consulta logs de auditoría
│   ├── InterviewController.cs     # Entrevistas con IA
│   └── QuestionsController.cs     # (legacy, preguntas estáticas)
├── Services/
│   ├── AuthService.cs             # Autenticación, BCrypt, lockout
│   ├── UserService.cs             # Gestión de usuarios
│   ├── AuditService.cs            # Logging de auditoría
│   ├── InterviewService.cs        # ★ Orquestador principal de entrevistas
│   ├── OllamaClient.cs            # Cliente HTTP para Ollama LLM
│   ├── QdrantSearchClient.cs      # Cliente HTTP para Qdrant vector search
│   ├── BehavioralQuestionProvider.cs  # Preguntas conductuales desde SQL
│   ├── InterviewSessionStore.cs   # CRUD de sesiones en EF Core
│   └── NullPublishEndpoint.cs     # Stub para MassTransit sin RabbitMQ
├── Repositories/
│   ├── UserRepository.cs          # Acceso a datos de usuarios
│   └── AuditRepository.cs         # Acceso a datos de auditoría
├── Data/
│   ├── UsersDbContext.cs           # EF Core DbContext para UsersDB
│   └── ScrapingReadDbContext.cs    # DbContext read-only para InterviewSimulator DB
├── DTOs/
│   ├── Auth/                      # LoginRequestDto, RegisterRequestDto, etc.
│   ├── User/                      # UserDto, PaginatedResult, etc.
│   ├── Interview/                 # StartInterviewRequestDto, InterviewSessionDto, etc.
│   └── Common/                    # ApiResponseDto<T>
├── Models/
│   ├── Usuario.cs, Rol.cs, etc.   # Entidades EF Core
│   └── Interview/                 # InterviewSession, InterviewMessage, OllamaModels, QdrantModels, etc.
├── Middleware/
│   ├── ExceptionHandlingMiddleware.cs  # Captura excepciones globales
│   └── AuditMiddleware.cs              # Log de requests/responses
├── Validators/                    # FluentValidation validators
├── Helpers/
│   └── JwtHelper.cs               # Generación de tokens JWT
├── Extensions/
│   └── ServiceExtensions.cs       # ★ Registro de todos los servicios DI
└── Program.cs                     # ★ Pipeline de la aplicación
```

### Pipeline de la aplicación (`Program.cs`)

```
Serilog → AddControllers → AddDatabase → AddApplicationServices →
AddJwtAuthentication → AddSwaggerDocumentation → AddValidators →
AddCorsPolicy → AddInterviewServices → AddMessaging → AddHealthChecksConfigured →
Build → ExceptionHandlingMiddleware → Swagger (dev) → HTTPS Redirect →
CORS (standalone) → Authentication → Authorization → AuditMiddleware →
HealthChecks (/health, /health/ready, /health/live) → MapControllers
```

### Formato de respuesta estándar

Todos los endpoints retornan `ApiResponseDto<T>`:
```json
{
  "success": true,
  "message": "Operación exitosa",
  "data": { ... },
  "errors": []
}
```

### DI Registration (`ServiceExtensions.cs`)

| Método | Registra |
|--------|----------|
| `AddDatabase` | `UsersDbContext` con SQL Server + retry (3 intentos, 5s) |
| `AddApplicationServices` | `UserRepository`, `AuditRepository`, `AuthService`, `UserService`, `AuditService`, `JwtHelper` |
| `AddJwtAuthentication` | JWT Bearer con `SymmetricSecurityKey`, ClockSkew = 0 |
| `AddSwaggerDocumentation` | Swagger con Bearer token support |
| `AddValidators` | FluentValidation auto-validation desde assembly |
| `AddInterviewServices` | `ScrapingReadDbContext`, `OllamaClient` (HttpClient), `QdrantSearchClient` (HttpClient), `BehavioralQuestionProvider`, `InterviewSessionStore`, `InterviewService` |
| `AddCorsPolicy` | CORS permisivo (solo para modo standalone sin gateway) |
| `AddMessaging` | MassTransit + RabbitMQ (o `NullPublishEndpoint` si no hay broker) |
| `AddHealthChecksConfigured` | SQL Server, Ollama, Qdrant, RabbitMQ health checks |

---

## 6. Frontend (React 19 + Vite)

### Estructura de archivos

```
Interview_TT/users-web/
├── src/
│   ├── App.jsx                    # ★ Router principal
│   ├── main.jsx                   # Entry point
│   ├── pages/
│   │   ├── Landing.jsx            # Página pública de inicio
│   │   ├── Login.jsx              # Formulario de login
│   │   ├── Register.jsx           # Formulario de registro
│   │   ├── Dashboard.jsx          # Dashboard admin
│   │   ├── Users.jsx              # Lista de usuarios (admin)
│   │   ├── UserDetail.jsx         # Detalle de usuario (admin)
│   │   ├── UserCreate.jsx         # Crear usuario (admin)
│   │   ├── UserEdit.jsx           # Editar usuario (admin)
│   │   ├── Profile.jsx            # Perfil del usuario
│   │   ├── InterviewSetup.jsx     # ★ Configuración de entrevista (tecnología + nivel)
│   │   ├── InterviewChat.jsx      # ★ Chat en tiempo real con el entrevistador IA
│   │   ├── InterviewResults.jsx   # ★ Resultados y evaluación
│   │   └── InterviewHistory.jsx   # ★ Historial de entrevistas del usuario
│   ├── components/
│   │   ├── Auth/
│   │   │   ├── ProtectedRoute.jsx # Guard: verifica auth + rol
│   │   │   └── SmartRedirect.jsx  # Redirige según rol (admin→dashboard, user→interview/setup)
│   │   ├── Layout/
│   │   │   ├── MainLayout.jsx     # Layout con Navbar
│   │   │   └── Navbar.jsx         # Navegación (Admin: Dashboard+Users+Audit, User: Entrevista IA)
│   │   └── UI/
│   │       ├── Spinner.jsx        # Loading spinner
│   │       ├── Modal.jsx          # Modal reutilizable
│   │       └── Pagination.jsx     # Componente de paginación
│   ├── contexts/
│   │   └── AuthContext.jsx        # ★ Estado global de auth (JWT + refresh tokens)
│   ├── services/
│   │   ├── api.js                 # Axios instance con interceptors para refresh token
│   │   ├── authService.js         # Login, register, logout, refresh
│   │   ├── userService.js         # CRUD usuarios
│   │   ├── interviewService.js    # ★ Entrevistas (start, sendMessage, end, getSession, getTechnologies)
│   │   └── auditService.js        # Consulta logs
│   └── test/                      # 31 tests con Vitest
├── Dockerfile                     # Build React → Nginx
├── nginx.conf                     # Sirve SPA + proxy /api/ → backend:8080
├── vite.config.js                 # Dev server en :3000, proxy /api → :5240
└── tailwind.config.js             # TailwindCSS v4
```

### Rutas del frontend

| Ruta | Componente | Acceso |
|------|-----------|--------|
| `/` | Landing | Público |
| `/login` | Login | Público |
| `/register` | Register | Público |
| `/redirect` | SmartRedirect | Autenticado |
| `/dashboard` | Dashboard | Admin |
| `/users` | Users | Admin |
| `/users/new` | UserCreate | Admin |
| `/users/:id` | UserDetail | Admin |
| `/users/:id/edit` | UserEdit | Admin |
| `/profile` | Profile | Autenticado |
| `/interview/setup` | InterviewSetup | Autenticado |
| `/interview/:sessionId` | InterviewChat | Autenticado |
| `/interview/:sessionId/results` | InterviewResults | Autenticado |
| `/interview/history` | InterviewHistory | Autenticado |

### InterviewSetup.jsx

- Carga tecnologías dinámicamente desde `/api/interviews/technologies`
- Siempre envía `tipoEntrevista: 'mixta'` (fijo, no hay selector)
- Siempre envía `duracionMinutos: 120` (sin límite práctico)
- El usuario solo elige: **tecnología** (dropdown dinámico) y **nivel** (Junior/Mid/Senior)

### Axios configuration

- `api.js` tiene interceptor que automáticamente refresca JWT expirado
- `startInterview`, `configureInterview` y `sendMessage` tienen `timeout: 120000` (2 min) por cold start de Ollama
- `endInterview` tiene `timeout: 300000` (5 min) porque la evaluación con prompt grande puede tardar 1-3 min según modelo y carga de GPU
- Otras llamadas usan timeout default

---

## 7. Módulo de Scraping

### Proyectos (12 .csproj)

```
Scraping_module/src/
├── InterviewSimulator.Scraping.Core/       # Interfaces, modelos, BaseScraper abstracto
├── InterviewSimulator.Scraping.Data/       # EF Core DbContext (ScrapingDbContext), entidades, repos
├── InterviewSimulator.Scraping.Classifier/ # Clasificación automática de categoría/dificultad
├── InterviewSimulator.Scraping.Scrapers/   # 30+ implementaciones concretas de scrapers
└── InterviewSimulator.Scraping.Worker/     # BackgroundService que orquesta todo
```

### BaseScraper (clase abstracta)

Todas las implementaciones de scrapers heredan de `BaseScraper`:

- **HTML parsing** con HtmlAgilityPack
- **Detección de idioma** — acepta `es` y `en`, rechaza `pt`
- **Deduplicación** — SHA-256 fingerprint del texto normalizado
- **Rate limiting** — delay configurable entre requests
- **User-Agent rotation** — pool de user agents
- **Método abstracto:** `ScrapeAsync()` que cada scraper implementa

### ScrapingOrchestrator

1. Lee lista de scrapers habilitados de configuración
2. Ejecuta cada scraper secuencialmente
3. Almacena `ScrapedQuestions` y `ScrapedDocuments` en SQL Server
4. Registra `ScrapingJobs` con estadísticas de ejecución

### Datos producidos

- **3,743 preguntas** en `ScrapedQuestions`
- **21,189 documentos** en `ScrapedDocuments`
- **47 tecnologías** únicas detectadas
- Fuentes: LeetCode, HackerRank, Glassdoor, Indeed, Stack Overflow, dev.to, Medium, y más

---

## 8. Módulo RAG

### Proyectos (6 .csproj)

```
Scraping_module/src/
├── InterviewSimulator.RAG.Core/       # Interfaces, modelos del pipeline
├── InterviewSimulator.RAG.Data/       # Entidad ProcessingStatus, DbContext
├── InterviewSimulator.RAG.Processing/ # Limpieza HTML, chunking, enriquecimiento
├── InterviewSimulator.RAG.Embedding/  # Cliente OpenAI (via Ollama) para embeddings
├── InterviewSimulator.RAG.VectorStore/# Cliente Qdrant para upsert de vectores
├── InterviewSimulator.RAG.Retrieval/  # RetrievalService para búsqueda semántica
└── InterviewSimulator.RAG.Worker/     # BackgroundService que ejecuta el pipeline
```

### Pipeline RAG

```
ScrapedQuestions/Documents (SQL)
    │
    ▼
HtmlTextCleaner — Limpia HTML, normaliza whitespace
    │
    ▼
Smart Chunker Router:
  ├── InterviewQuestionChunker (Q&A format)
  └── RecursiveTextChunker (documentos, target 750 tokens)
    │
    ▼
Metadata Enrichment — Categoría, tags, dificultad
    │
    ▼
Embedding Generation — nomic-embed-text via Ollama (768 dims)
    │
    ▼
Qdrant Upsert — Colección "interview_questions"
```

### Configuración del pipeline

- **Modelo de embeddings:** `nomic-embed-text` (768 dimensiones, Cosine similarity)
- **Chunk size target:** 750 tokens
- **Batch size:** Configurable en `RagPipeline` settings
- **Resiliencia:** Polly retry + circuit breaker para llamadas a OpenAI/Ollama
- **Tracking:** Cada pregunta tiene estado en tabla `ProcessingStatuses`

### Resultado en Qdrant

- **Colección:** `interview_questions`
- **29,371 vectores** almacenados
- **768 dimensiones** (Cosine)
- **Payload por punto:** `text`, `question_text`, `category`, `difficulty_level`, `source_name`, `tags`
- **Almacenamiento:** ~640MB en disco (`data/qdrant/`)

---

## 9. Bases de Datos

### SQL Server 2022

Dos bases de datos en una instancia:

#### UsersDB (Interview_TT)

| Tabla | Propósito |
|-------|-----------|
| `Roles` | Admin, User |
| `Usuarios` | Id (GUID), Nombre, Email, PasswordHash, RolId, Activo, Bloqueado, IntentosLogin, etc. |
| `RefreshTokens` | Token, FechaExpiracion, Revocado, DireccionIP, UserAgent |
| `LoginAttempts` | Email, Exitoso, DireccionIP, MensajeError, Fecha |
| `AuditLogs` | UsuarioId, Accion, Entidad, EntidadId, ValoresAnteriores, ValoresNuevos |
| `InterviewSessions` | ★ Id (GUID), UsuarioId, TipoEntrevista, Tecnologia, Nivel, Estado, SystemPrompt, ContextoRecuperado, EvaluacionJson, DuracionMinutos |
| `InterviewMessages` | ★ SessionId, Rol (system/entrevistador/candidato), Contenido, Orden |
| `vw_UsuariosActivos` | Vista: usuarios activos con nombre de rol |

**Usuario admin por defecto:** `admin@sistema.com` / `Admin123!`

#### InterviewSimulator (Scraping_module)

| Tabla | Propósito |
|-------|-----------|
| `ScrapedSources` | Fuentes de scraping (nombre, URL, tipo, frecuencia) |
| `ScrapedQuestions` | ★ Preguntas scrapeadas: QuestionText, Category(INT), DifficultyLevel(INT), Tags, Technology, HashFingerprint, IsActive, IsDuplicate |
| `ScrapedDocuments` | Documentos scrapeados: Title, Content, Category, Tags, Technology, WordCount, ChunkIndex |
| `ScrapingJobs` | Registro de ejecuciones del scraper |
| `ProcessingStatuses` | Estado de procesamiento RAG por pregunta |
| `BehavioralQuestions` | 50 preguntas conductuales con seed (QuestionText, Category, Competency, Difficulty, EvaluationCriteria JSON, RedFlags JSON) |

**Nota importante:** Las tablas de `InterviewSimulator` se crean en `init-all-databases.sql` (no por EF Core EnsureCreated) porque EnsureCreated no crea tablas si la DB ya existe.

### Qdrant

- **Colección:** `interview_questions`
- **Vectores:** 29,371
- **Dimensiones:** 768 (Cosine)
- **API:** REST en puerto 6333, gRPC en 6334
- **Dashboard:** http://localhost:6333/dashboard

---

## 10. Flujo de Entrevista con IA

### Archivo principal: `InterviewService.cs`

### Paso 1: Inicio (`ConfigureInterviewAsync` — flow principal usado por el frontend)

1. Valida request: nivel (Junior/Mid/Senior), tipo (tecnica/behavioral/mixta — default `mixta`), perfil + tecnologías seleccionadas
2. Carga el catálogo (`IProfileService.LoadForInterviewAsync`) para validar perfil + techs
3. Busca contexto técnico en **Qdrant** con filtros `must` (category=Technical, difficulty=nivel) + `should` (cualquiera de las techs). Con reranker activo: `topK × PoolMultiplier` candidatos (default 10×4=40). Aleatorización: shuffle previo del pool.
4. Reranker LLM ordena los 40 candidatos y selecciona los top 10 más relevantes al perfil
5. Busca preguntas conductuales en **SQL Server** (`BehavioralQuestions`, muestreo estratificado aleatorio: 1 por categoría → 5 al azar)
6. Construye **system prompt** con instrucciones + perfil + 10 técnicas + 5 conductuales (`BuildSystemPromptForProfile`)
7. Crea `InterviewSession` + `InterviewSessionTechnologies` en transacción retriable (ver "Decisiones de Diseño")
8. Persiste system prompt como mensaje orden 0
9. Llama a **Ollama** con `[system, kickoff_user_message]` — el kickoff "Hola, estoy listo/a para empezar la entrevista." es un mensaje sintético NO PERSISTIDO que evita que el LLM colapse al modo "asistente genérico" cuando no tiene a quién responder
10. Persiste respuesta del entrevistador (T1, opener), publica evento `EntrevistaIniciada` a RabbitMQ

### Paso 2: Conversación (`SendMessageAsync` — schedule en bloques)

Cada llamada del frontend sigue este flujo:

1. Valida sesión (existe, pertenece al usuario, está "EnCurso", no excede `MaxMensajesPorSesion`)
2. Persiste mensaje del candidato
3. Publica evento `RespuestaRecibida`
4. Construye `ollamaMessages` = `[system, ...historial, candidate_actual]`
5. **Inyección de instrucción forzada según turno** (ver "Schedule de turnos" más abajo): se anexa al final del system message principal (NO como trailing system separado — eso causa que Llama 3.1 emita EOS inmediato; verificado en logs)
6. Llama a Ollama con **retry escalonado** (3 intentos, ver "Retry de Ollama")
7. Detecta marcador de cierre con regex tolerante o `LooksLikeFarewell` (auto-marker si LLM olvida)
8. Persiste respuesta del entrevistador
9. Si todos los retries fallan, **borra el mensaje del candidato persistido** (vía `DeleteMessageByOrdenAsync`) para permitir reenvío limpio sin duplicado, y devuelve error al frontend

### Schedule de turnos (entrevista en bloques: 5 conductuales + 5 técnicas)

```
T1  → opener (warm-up conversacional, lo genera ConfigureInterview)

── BLOQUE CONDUCTUAL ──
T2  → conductual #0 (forzado vía system-prompt anexo)
T3  → conductual #1
T4  → conductual #2
T5  → conductual #3
T6  → conductual #4

── BLOQUE TÉCNICO ──
T7  → técnica (forzado: "tema NUEVO, no repitas")
T8  → técnica
T9  → técnica
T10 → técnica
T11 → técnica

T12 → cierre obligatorio con [FIN_ENTREVISTA]
```

**Total: 12 turnos del entrevistador, ~10 preguntas reales (5+5).**

Definido en `InterviewService.cs`:

```csharp
private static readonly Dictionary<int, int> ForcedBehavioralSchedule = new()
{
    { 2, 0 }, { 3, 1 }, { 4, 2 }, { 5, 3 }, { 6, 4 }
};
private static readonly HashSet<int> ForcedTechnicalTurns = new() { 7, 8, 9, 10, 11 };
private const int TurnoCierreObligatorio = 12;
```

Para conductuales se inyecta el `QuestionText` específico (de las 5 random extraídas de BD), de modo que las 5 conductuales seleccionadas SIEMPRE se cubren. Para técnicas solo se instruye "haz una técnica nueva" — Qwen elige libremente del pool de 10 técnicas en su contexto.

Diseño en bloques (no intercalado) tras observar que Llama/Qwen entran en loop si los turnos "libres" intercalan: el LLM se queda en "modo conductual" y repite las mismas 5. Con bloques explícitos cada fase es un "modo" claro.

### Retry de Ollama (3 intentos escalonados)

En `SendMessageAsync`, el llamado al LLM tiene estrategia de degradación:

| Intento | Estrategia |
|---------|-----------|
| 1 | Input completo (system con forced anexado + historial + user) |
| 2 | SIN forced (system limpio) — descarta hipótesis de que la inyección rompa |
| 3 | Historial recortado a últimos 6 mensajes — descarta desbordamiento de contexto |

Si los 3 fallan: borra el mensaje del candidato persistido y devuelve `"El entrevistador tardó demasiado en responder. Por favor reenvía tu mensaje."` — así el frontend puede reintentar sin generar duplicados.

### Detección de cierre (3 capas)

1. **Marcador explícito**: regex tolerante `[\[\(\*"']{0,3}\s*FIN[_\s]+ENTREVISTA\s*[\]\)\*"']{0,3}` — atrapa `[FIN_ENTREVISTA]`, `(Fin_Entrevista)`, `**FIN_ENTREVISTA**`, `[Fin Entrevista]`, `"FIN_ENTREVISTA"`, etc.
2. **Auto-marker (`LooksLikeFarewell`)**: si la respuesta tiene ≥2 señales de despedida (`"agradecerte por tu tiempo"`, `"ha sido un placer"`, `"hemos cubierto todo"`, etc.) y no termina con pregunta abierta, se marca como finalizada del lado servidor.
3. **Botón manual del frontend**: `Finalizar entrevista` siempre disponible en la UI, dispara `EndInterviewAsync` directamente.

### Paso 3: Finalización (`EndInterviewAsync`)

1. Valida sesión (existe, pertenece al usuario, tiene respuestas del candidato)
2. Si ya está `Finalizada` con `EvaluacionJson`, retorna la evaluación existente (idempotente)
3. Construye prompt de evaluación con todo el historial
4. Envía a Ollama con `temperature: 0.3` y `maxTokens: 2048`
5. Intenta parsear JSON de evaluación (hasta 3 intentos)
6. Si falla el parseo, genera evaluación fallback
7. Actualiza sesión: Estado="Finalizada", FechaFin, EvaluacionJson
8. Publica evento `SesionFinalizada`

### System Prompt (construido dinámicamente)

El template base está en `Prompts/system-interview.txt` (recurso embebido). Se enriquece dinámicamente con el perfil seleccionado, las 10 técnicas reranked y las 5 conductuales random.

Estructura del prompt resultante:

```
[Reglas generales: rol, idioma, una pregunta por turno, feedback,
 follow-ups, no finalizar por cuenta propia, anti-chatbot opener,
 confidencialidad — sin mencionar instrucciones internas al candidato]

ESTRUCTURA EN DOS BLOQUES:
- Warm-up conversacional (apertura)
- Bloque conductual: ~5 preguntas conductuales seguidas
- Bloque técnico: ~5 preguntas técnicas seguidas
- Cierre breve

PERFIL DEL CANDIDATO: [puesto, descripción, nivel, stack]

PREGUNTAS CRUZADAS: (si stack ≥ 2 techs)

CONTEXTO TÉCNICO: [10 preguntas/chunks de Qdrant rerankeados]

MATERIAL DE REFERENCIA: [5 documentos para evaluar respuestas]

TEMAS CONDUCTUALES PARA ESTA ENTREVISTA: [5 random de BD con
 competencia, criterios STAR, red flags]
```

Tamaño típico: ~7,000-8,000 tokens. Por eso el `num_ctx` está en 16384 (default de Ollama es 2048, insuficiente).

### QdrantSearchClient (búsqueda de contexto técnico)

- Usa API REST Scroll con filtros `must` (category, difficulty_level) + `should` (cualquiera de las tecnologías seleccionadas, OR filter)
- **Randomización:** Recibe TODOS los puntos que cumplen filtros, luego `OrderBy(Random.Shared.Next()).Take(limit)` para obtener el pool del reranker
- Pool del reranker: `topK × PoolMultiplier` (default 10×4 = 40 candidatos)

### LlmReranker (reordena candidatos por relevancia)

- Llama a Ollama con `temperature: 0.0` (determinista) y prompt "ordena estos 40 fragmentos por relevancia a esta consulta"
- Devuelve un JSON array de índices ordenados, toma los primeros `topK` (default 10)
- Si el reranker falla (Ollama caído, JSON inválido), degrada a "toma los primeros K del pool original"

### BehavioralQuestionProvider

- Lee de tabla `BehavioralQuestions` en InterviewSimulator DB
- 50 preguntas seed con: competencia (Liderazgo, Trabajo en equipo, Adaptabilidad, etc.), criterios de evaluación, red flags
- **Muestreo estratificado aleatorio:** GroupBy(Category) → 1 random por categoría con `EF.Functions.Random()` → mezcla con `Random.Shared.Next()` → toma 5
- Filtra por nivel (Junior/Mid/Senior) si se especifica

### OllamaClient

| Parámetro | Valor por defecto | Configurable vía |
|-----------|-------------------|------------------|
| Modelo | `qwen2.5:7b` | `OLLAMA_CHAT_MODEL` env var |
| Temperature | `0.7` (chat), `0.3` (evaluación), `0.0` (reranker) | `Ollama:Temperature` |
| Max tokens | `1024` (chat), `2048` (evaluación), `512` (reranker) | `Ollama:MaxTokens` |
| `num_ctx` | `16384` | `OLLAMA_NUM_CTX` env var |
| Timeout HTTP | `120s` | Constructor del HttpClient |
| Endpoint | `POST /api/chat` | — |

**Notas críticas:**
- `OllamaRequest.Model`, `OllamaOptions.Temperature`, `MaxTokens` y `NumCtx` son `nullable` — el cliente aplica defaults solo si el caller no especificó valor. Antes eran tipos value con default literal, lo que hacía que `??=` jamás disparara y el override de `OLLAMA_CHAT_MODEL` se ignorara.
- `num_ctx=16384` es esencial: el default de Ollama (2048) trunca silenciosamente el system prompt que ya pesa ~2K tokens, causando que el LLM "olvide" sus reglas a media entrevista.

---

## 11. Sistema de Evaluación

### Prompt de evaluación (`BuildEvaluationPrompt`)

Envía todo el historial de la entrevista al LLM pidiendo JSON:

```json
{
  "puntuacionGeneral": 75,
  "nivelEvaluado": "Mid",
  "competencias": [
    {
      "nombre": "Conocimiento técnico",
      "puntuacion": 4,
      "justificacion": "Demostró dominio sólido de..."
    }
  ],
  "resumenGeneral": "El candidato mostró...",
  "fortalezas": ["Comunicación clara", "..."],
  "areasDeMejora": ["Podría profundizar en...", "..."],
  "recomendacion": "Apto"
}
```

### Competencias evaluadas

- Conocimiento técnico (dominio del tema)
- Resolución de problemas (razonamiento, enfoque analítico)
- Comunicación (claridad, estructura de respuestas)
- Experiencia práctica (ejemplos reales, profundidad)
- Competencias conductuales (solo en mixta/behavioral): liderazgo, trabajo en equipo, adaptabilidad

### Escala

- `puntuacionGeneral`: 0-100
- `competencias[].puntuacion`: 1-5
- `recomendacion`: "Apto" | "Con reservas" | "No apto"

### Fallback

Si Ollama no devuelve JSON válido después de 3 intentos:
```json
{
  "puntuacionGeneral": 0,
  "nivelEvaluado": "N/A",
  "resumenGeneral": "No se pudo generar la evaluación automática...",
  "recomendacion": "Con reservas"
}
```

---

## 12. Autenticación y Seguridad

### JWT

- **Algoritmo:** HMAC-SHA256 (`SymmetricSecurityKey`)
- **Expiración:** Configurable (default 60 min)
- **ClockSkew:** 0 en interview-api, 30s en gateway
- **Claims:** `userId`, `email`, `rol`
- **Refresh tokens:** Almacenados en SQL, con rotación y revocación

### BCrypt

- **Work Factor:** 11
- **Implementación:** `BCrypt.Net-Next`

### Lockout

- **Max intentos:** 5 (configurable `Security:MaxLoginAttempts`)
- **Duración bloqueo:** 30 min (configurable `Security:LockoutDurationMinutes`)
- **Tracking:** Tabla `LoginAttempts` + campo `IntentosLogin` en `Usuarios`

### Middleware

1. **ExceptionHandlingMiddleware** — Captura excepciones no manejadas, retorna `ApiResponseDto` con 500
2. **AuditMiddleware** — Log de cada request/response (método, path, usuario, IP, duración)

---

## 13. Mensajería (RabbitMQ + MassTransit)

### Eventos publicados por `InterviewService`

| Evento | Cuándo | Datos |
|--------|--------|-------|
| `EntrevistaIniciada` | Al crear sesión | SessionId, UserId, Tipo, Tecnologia, Nivel |
| `RespuestaRecibida` | Al recibir mensaje del candidato | SessionId, UserId, MensajeId, Orden, Contenido |
| `SesionFinalizada` | Al evaluar entrevista | SessionId, UserId, EvaluacionJson, DuracionSegundos, TotalMensajes |

### Configuración

- **MassTransit** con `KebabCaseEndpointNameFormatter`
- Si no hay `RabbitMq:Host`, se registra `NullPublishEndpoint` (stub que no hace nada)
- Los eventos se publican con `PublishSafeAsync` que atrapa excepciones sin romper el flujo principal

---

## 14. SharedContracts

### Ruta: `src/SharedContracts/`

Paquete compartido con los eventos de dominio usados por MassTransit:

```csharp
namespace SharedContracts.Events;

public record EntrevistaIniciada { SessionId, UserId, Tipo, Tecnologia, Nivel, Timestamp }
public record RespuestaRecibida { SessionId, UserId, MensajeId, Orden, Contenido, Timestamp }
public record SesionFinalizada { SessionId, UserId, EvaluacionJson, DuracionSegundos, TotalMensajes, Timestamp }
```

Referenciado por `Interview_Base` y potencialmente por futuros consumers.

---

## 15. Health Checks

### Interview API (`/health`)

| Check | Target | Tag |
|-------|--------|-----|
| sqlserver-users | SQL Server UsersDB | ready |
| ollama | `{OllamaUrl}/api/tags` | ready |
| qdrant | `{QdrantUrl}/readyz` | ready |
| rabbitmq | AMQP connection | ready |

### API Gateway (`/health`)

| Check | Target | Tag |
|-------|--------|-----|
| interview-api | `{InterviewApiUrl}/health` | downstream |
| qdrant | `{QdrantUrl}/readyz` | downstream |
| ollama | `{OllamaUrl}/api/tags` | downstream |
| sqlserver | SQL Server connection | downstream |
| rabbitmq | AMQP connection | downstream |

**Endpoints:**
- `/health` — Todos los checks
- `/health/ready` — Solo checks con tag "ready"/"downstream"
- `/health/live` — Siempre healthy (liveness probe)

---

## 16. Configuración y Variables de Entorno

### `.env` (raíz del monorepo)

```env
SA_PASSWORD=<password SQL Server>
JWT_SECRET=<clave secreta JWT min 32 chars>
JWT_ISSUER=UsersAPI
JWT_AUDIENCE=UsersAPI
JWT_EXPIRATION_MINUTES=60
JWT_REFRESH_DAYS=7
SECURITY_MAX_LOGIN_ATTEMPTS=5
SECURITY_LOCKOUT_MINUTES=30
OLLAMA_CHAT_MODEL=qwen2.5:7b           # Modelo de chat (Qwen 2.5 7B). Alternativas: llama3.1:8b, gemma2:9b
OLLAMA_EMBED_MODEL=nomic-embed-text    # Modelo de embeddings (768 dims)
OLLAMA_NUM_CTX=16384                   # Ventana de contexto. Subir a 32768 si se desborda
RABBITMQ_USER=guest
RABBITMQ_PASSWORD=guest
GATEWAY_PORT=5000
FRONTEND_PORT=3000
INTERVIEW_API_PORT=5240
```

### Puertos por defecto

| Servicio | Puerto |
|----------|--------|
| Frontend (Nginx) | 3000 |
| API Gateway | 5000 |
| Interview API | 5240 |
| SQL Server | 1433 |
| Qdrant REST | 6333 |
| Qdrant gRPC | 6334 |
| Ollama | 11434 |
| RabbitMQ AMQP | 5672 |
| RabbitMQ Management | 15672 |

---

## 17. Comandos de Operación

### Arrancar todo (modo normal)

```bash
cd /home/angel/InterviewSimulator
docker compose up -d --build
```

### Parar sin perder datos

```bash
docker compose down          # Para contenedores, preserva volúmenes
# NUNCA usar: docker compose down -v  ← BORRA volúmenes
```

### Reiniciar un servicio específico

```bash
docker compose restart interview-api
docker compose restart api-gateway
```

### Rebuild un servicio

```bash
docker compose up -d --build interview-api
```

### Ejecutar scraping (bajo demanda)

```bash
docker compose --profile pipeline up scraping-worker    # Scraping
docker compose --profile pipeline up rag-worker          # RAG (después del scraping)
```

### Ver logs

```bash
docker compose logs -f interview-api
docker compose logs -f api-gateway
docker compose logs --tail 50 ollama
```

### Tests

```bash
# Backend (101 xUnit tests)
cd Interview_TT/Interview_Base.Tests && dotnet test

# Frontend (31 Vitest tests)
cd Interview_TT/users-web && npx vitest run

# Lint frontend
cd Interview_TT/users-web && npm run lint
```

---

## 18. Estado Actual de los Datos

| Recurso | Cantidad | Fuente |
|---------|----------|--------|
| Vectores en Qdrant | 29,371 | Pipeline RAG ejecutado previamente |
| Preguntas scrapeadas | 3,743 | 30+ scrapers |
| Documentos scrapeados | 21,189 | 30+ scrapers |
| Preguntas behavioral (seed) | 50 | `init-all-databases.sql` |
| Tecnologías únicas | 47 | Extraídas de ScrapedQuestions |
| Almacenamiento Qdrant | ~640MB | `data/qdrant/` bind mount |

Los datos fueron migrados desde una ejecución previa del Scraping_module en Windows:
- Qdrant: copiados desde `C:\Users\Angel\source\repos\Scraping_module\data\qdrant`
- SQL Server: migrados via mdf/ldf file copy + `CREATE DATABASE ... FOR ATTACH`

---

## 19. Decisiones de Diseño y Problemas Resueltos

### EF Core EnsureCreated no crea tablas en DB existente

**Problema:** El init-script creaba la base InterviewSimulator vacía, y EnsureCreated del worker veía que la DB existía y no creaba las tablas del scraping.  
**Solución:** Crear todas las tablas (ScrapedSources, ScrapedQuestions, ScrapedDocuments, ScrapingJobs, ProcessingStatuses) directamente en `init-all-databases.sql` con guardias `IF NOT EXISTS`.

### Ollama cold start (60+ segundos)

**Problema:** La primera llamada a Ollama tarda 60+ segundos mientras carga el modelo en memoria.  
**Solución:** Timeout de 120s en frontend (`interviewService.js`) y backend (`OllamaClient` HttpClient timeout).

### Randomización de preguntas

**Problema:** Qdrant scroll devuelve resultados en orden determinístico, causando que entrevistas repetidas con misma tecnología sean idénticas.  
**Solución:** Over-fetch (4x el límite, max 100) + `OrderBy(Random.Shared.Next()).Take(limit)` en `QdrantSearchClient`. Además, el system prompt instruye al LLM a variar el orden y reformular preguntas.

### El LLM terminaba la entrevista prematuramente

**Problema:** llama3.1:8b terminaba la entrevista después de 4 preguntas con un resumen final.  
**Solución:** Instrucciones explícitas en el system prompt + schedule server-side que fuerza turno-por-turno qué tipo de pregunta hacer (`ForcedBehavioralSchedule`, `ForcedTechnicalTurns`, `TurnoCierreObligatorio`). Esto convierte un LLM 8B (poco confiable siguiendo cuotas) en una conversación estructurada y predecible.

### Migración de Llama 3.1 8B a Qwen 2.5 7B

**Problema:** Llama 3.1 8B tenía instruction-following inconsistente: ignoraba la regla "una pregunta por turno", filtraba vocabulario interno del prompt al candidato (eco-leak), y producía respuestas vacías cuando se le metía un system message después del último user (verificado en logs: `evalTokens=1, doneReason=stop`).  
**Solución:** Migración a `qwen2.5:7b` (mismo tamaño, mismo VRAM, drop-in via env var). Qwen tiene instruction following significativamente mejor en español, sigue las reglas del prompt sin filtrar internals, y no colapsa a EOS con prompts largos. Llama 3.1 sigue disponible como fallback (cambio de modelo es 1 línea en `.env`).

### `OllamaRequest.Model` con default literal rompía el override por env var

**Problema:** `OllamaRequest.Model` se inicializaba con `"llama3.1:8b"` literal. En `OllamaClient.GenerateAsync`, el override `request.Model ??= _model` (con `_model` viniendo de config) jamás disparaba porque `Model` nunca era null. Resultado: aunque `OLLAMA_CHAT_MODEL=qwen2.5:7b`, el sistema seguía usando Llama silenciosamente.  
**Solución:** Cambiar `Model` a `string?` (nullable). El mismo patrón se aplicó a `Temperature?`, `MaxTokens?`, `NumCtx?` para que un `OllamaOptions { Temperature = 0.0f }` (intencional del LlmReranker) no fuera sobrescrito al default 0.7.

### Ollama trunca silenciosamente con `num_ctx=2048`

**Problema:** Por defecto Ollama usa `num_ctx=2048` aunque el modelo soporte 128K. Como el system prompt pesa ~2K tokens y la conversación crece, el modelo perdía el inicio del prompt (las reglas) a media entrevista, generando respuestas incoherentes, mezcla de fragmentos de turnos viejos, y repetición de preguntas.  
**Solución:** Configurar `num_ctx=16384` explícitamente en `OllamaOptions` y exponer como env var `OLLAMA_NUM_CTX`. Suficiente para entrevistas de 10-12 turnos sin truncado.

### Trailing system message rompe Llama 3.1

**Problema:** Para forzar conductuales en turnos específicos, originalmente se agregaba un `system` message al final del array de mensajes (después del último `user`). Llama 3.1 interpretaba esto como "la conversación cerró" y emitía EOS inmediato (`evalTokens=1`).  
**Solución:** En vez de trailing system, anexar la instrucción forzada al FINAL del system message principal (`ollamaMessages[0].Content += "\n\n=== INSTRUCCIÓN PRIORITARIA ==="`). Single system block, no rompe el chat template, no causa EOS. Qwen 2.5 también respeta esta variante.

### Respuestas vacías de Ollama persistidas como mensajes vacíos

**Problema:** Cuando Ollama devolvía `message.content = ""`, el cliente retornaba string vacío y `SendMessageAsync` lo persistía como mensaje del entrevistador. El frontend mostraba burbuja vacía y el usuario escribía "?" para reintentar — generando mensajes basura en BD.  
**Solución:** Retry escalonado de 3 intentos en `SendMessageAsync` (intento 2 sin forced injection, intento 3 con historial recortado). Si los 3 fallan, se BORRA el mensaje del candidato persistido (vía `DeleteMessageByOrdenAsync`) y se devuelve error claro al frontend para reintento limpio sin duplicar.

### YARP timeout 504 al evaluar entrevista

**Problema:** `EndInterviewAsync` (evaluación con LLM, prompt grande) puede tardar 1-3 min. El gateway YARP usa `HttpRequest.ActivityTimeout = 100s` por defecto, devolvía 504 al frontend aunque el backend completara la evaluación correctamente. El usuario veía "Error al finalizar" pero la sesión SÍ quedaba evaluada en BD.  
**Solución:** `HttpRequest.ActivityTimeout = "00:05:00"` en el cluster `interview-api` del `appsettings.json` del gateway, y `timeout: 300000` en el `endInterview` del frontend (defensa en profundidad).

### Transacciones EF con `EnableRetryOnFailure` requieren `ExecutionStrategy`

**Problema:** Al iniciar entrevista con `CreateWithTechnologiesAsync`, se abría una transacción manual con `BeginTransactionAsync()`. Como el `UsersDbContext` está configurado con `EnableRetryOnFailure` (SqlServerRetryingExecutionStrategy), eso lanzaba: *"The configured execution strategy 'SqlServerRetryingExecutionStrategy' does not support user-initiated transactions."*  
**Solución:** Envolver la transacción en `_context.Database.CreateExecutionStrategy().ExecuteAsync(...)` para que EF reintente el bloque completo como unidad atómica.

### Loop infinito de conductuales cuando se intercalaban

**Problema:** Versiones anteriores del schedule alternaban conductual/técnica turno-por-turno (T2:cond, T3:tec, T4:cond...). El LLM, viendo las 5 conductuales en su contexto, las trataba como "to-do list" y las repetía cíclicamente cada 5 turnos.  
**Solución:** Schedule en BLOQUES — primero los 5 turnos de conductuales seguidas (T2-T6), después los 5 de técnicas seguidas (T7-T11), cierre en T12. Cada fase es un "modo" claro y el LLM no se queda atrapado decidiendo "¿qué tipo toca?".

### Marcador `[FIN_ENTREVISTA]` con variantes inventadas

**Problema:** El LLM a veces escribía `(Fin_Entrevista)`, `**FIN_ENTREVISTA**`, `[Fin Entrevista]`, etc. El detector estricto fallaba y la entrevista quedaba `EnCurso`.  
**Solución:** Regex tolerante `[\[\(\*"']{0,3}\s*FIN[_\s]+ENTREVISTA\s*[\]\)\*"']{0,3}` que captura corchetes/paréntesis/asteriscos/comillas opcionales. Plus auto-marker (`LooksLikeFarewell`) que detecta despedidas naturales por keywords y marca `entrevistaFinalizada=true` aunque el LLM olvide el marcador del todo.

### Kickoff message para evitar opener tipo chatbot

**Problema:** Al generar el opener con solo `[system]` (sin user message), Llama 3.1 a veces colapsaba al modo "asistente genérico" y respondía con "¿En qué puedo ayudarte hoy?" en vez del rol entrevistadora.  
**Solución:** En `ConfigureInterviewAsync` y `StartInterviewAsync`, mandar `[system, user: "Hola, estoy listo/a para empezar la entrevista."]` para la generación del opener. El user kickoff NO se persiste — solo orienta al modelo en la primera generación. Patrón estándar usado por ChatGPT/Claude.

### Workers no deben auto-iniciar

**Problema:** El scraping y RAG workers arrancaban con `docker compose up`.  
**Solución:** Perfil `pipeline` en docker-compose. Solo se ejecutan con `--profile pipeline`.

### MassTransit sin RabbitMQ

**Problema:** En desarrollo local sin RabbitMQ, MassTransit no puede inyectar `IPublishEndpoint`.  
**Solución:** `NullPublishEndpoint` stub + `PublishSafeAsync` wrapper que atrapa excepciones de publicación sin romper el flujo de la entrevista.
