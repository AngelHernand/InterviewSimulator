# InterviewSimulator

Monorepo del **Simulador de Entrevistas de Trabajo**, una plataforma de
microservicios para practicar entrevistas técnicas y behavioral con un
LLM local (Ollama) apoyado por un pipeline RAG sobre más de 30 fuentes
web.

Esta revisión unifica los dos prototipos iniciales bajo una **infraestructura
compartida** con API Gateway (YARP) y Message Broker (RabbitMQ + MassTransit).

## Arquitectura

```
                     ┌────────────┐
  Browser ──HTTP────▶│  frontend  │ (React + Nginx, :3000)
                     └─────┬──────┘
                           │  /api/*  (network alias "backend" → api-gateway)
                           ▼
                     ┌────────────┐
                     │ api-gateway│ (YARP + JWT + Rate Limit, :5000)
                     │  .NET 8    │
                     └─────┬──────┘
                           │
                           ▼
                     ┌────────────┐
                     │interview-  │
                     │    api     │ (ASP.NET Core 8, :5240 interno :8080)
                     └──┬──┬──┬──┬┘
                        │  │  │  │
    ┌───────────────────┘  │  │  └───────────────┐
    ▼                      ▼  ▼                  ▼
┌─────────┐          ┌─────────┐  ┌────────┐  ┌──────────┐
│sqlserver│          │  ollama │  │ qdrant │  │ rabbitmq │
│ :1433   │          │ :11434  │  │ :6333  │  │ :5672    │
└─────────┘          └─────────┘  └────────┘  └──────────┘
  │                                  ▲             ▲
  │                                  │             │ publish events
  │                                  │             │ (Masstransit)
  │  ┌────────────────┐              │
  └──│ scraping-worker│──────────────┘ (one-shot)
     └────────┬───────┘
              │ SELECT pendientes
              ▼
     ┌────────────────┐
     │   rag-worker   │ (one-shot: clean→chunk→embed→Qdrant)
     └────────────────┘
```

## Estructura del monorepo

```
InterviewSimulator/
├── docker-compose.yml               ← UNIFICADO (stack completa)
├── docker-compose.override.yml      ← overrides de desarrollo
├── .env.example                     ← plantilla de variables
├── docker/
│   ├── init-all-databases.sql       ← UsersDB + InterviewSimulator
│   └── init-all-databases.sh
├── InterviewSimulator.sln           ← solución unificada (16 csproj)
│
├── src/
│   ├── ApiGateway/                  ← YARP + JWT + rate limit + health
│   └── SharedContracts/             ← contratos MassTransit (eventos)
│
├── Interview_TT/                    ← Prototipo 1 (MS1: entrevista)
│   ├── Interview_Base/              ← ASP.NET Core 8 API
│   ├── Interview_Base.Tests/        ← 101 tests xUnit
│   ├── users-web/                   ← React 19 + Vite
│   ├── docker/                      ← scripts SQL standalone (legacy)
│   └── docker-compose.yml           ← compose standalone (opcional)
│
└── Scraping_module/                 ← Prototipo 2 (MS2: scraping + RAG)
    ├── src/
    │   ├── InterviewSimulator.Scraping.*   (5 proyectos)
    │   └── InterviewSimulator.RAG.*        (7 proyectos)
    ├── tests/
    └── docker-compose.yml           ← compose standalone (opcional)
```

## Servicios del compose unificado

| Servicio         | Imagen / build                       | Puerto host              | Rol |
|------------------|--------------------------------------|--------------------------|-----|
| `sqlserver`      | mcr.microsoft.com/mssql/server:2022  | 1433                     | BDs: `UsersDB` y `InterviewSimulator` |
| `sqlserver-init` | mssql:2022 (entrypoint script)       | —                        | Crea ambas BDs (one-shot) |
| `qdrant`         | qdrant/qdrant                        | 6333 / 6334              | Vector DB (colección `interview_questions`) |
| `ollama`         | ollama/ollama                        | 11434                    | LLM local (chat + embeddings) |
| `ollama-pull`    | ollama/ollama                        | —                        | Descarga el modelo de chat configurado (`OLLAMA_CHAT_MODEL`, default `qwen2.5:7b`) y `nomic-embed-text` (one-shot) |
| `rabbitmq`       | rabbitmq:3-management                | 5672 / 15672             | Message broker + Management UI |
| `scraping-worker`| build Scraping_module                | —                        | Scrape 30+ sitios → SQL Server (one-shot) |
| `rag-worker`     | build Scraping_module                | —                        | clean → chunk → embed → Qdrant (one-shot) |
| `interview-api`  | build Interview_TT                   | 5240 → 8080              | Backend, publica eventos MassTransit |
| `api-gateway`    | build src/ApiGateway                 | **5000** → 8080          | Entry point HTTP público |
| `frontend`       | build Interview_TT/users-web         | 3000                     | React SPA |

Red única: `interview-network`. Volúmenes: `sqlserver_data`, `qdrant_data`, `ollama_data`, `rabbitmq_data`.

## Cómo levantar todo

```bash
# 1. Clonar y configurar variables
cp .env.example .env
# Editar .env si quieres cambiar puertos, contraseñas o el JWT secret

# 2. Levantar la stack completa
docker compose up -d --build

# 3. Esperar a que ollama-pull descargue los modelos (puede tardar)
docker compose logs -f ollama-pull

# 4. Verificar health del gateway
curl http://localhost:5000/health

# 5. Abrir el frontend
#    → http://localhost:3000
#    Credenciales por defecto: admin@sistema.com / Admin123!
```

### Endpoints públicos

| URL                                       | Descripción |
|-------------------------------------------|-------------|
| `http://localhost:3000`                   | Frontend React |
| `http://localhost:5000/swagger`           | Swagger del gateway (agrega el downstream de interview-api) |
| `http://localhost:5000/health`            | Health check agregado (interview-api, sqlserver, ollama, qdrant, rabbitmq) |
| `http://localhost:5000/health/ready`      | Solo dependencias downstream |
| `http://localhost:5000/health/live`       | Liveness (proceso) |
| `http://localhost:15672`                  | RabbitMQ Management UI (guest/guest) |
| `http://localhost:6333/dashboard`         | Qdrant dashboard |

## Rate limiting (en el gateway)

| Ruta                  | Política     | Límite        |
|-----------------------|--------------|---------------|
| `/api/auth/login`     | `auth-login` | **20 req/min** por IP |
| Todo lo demás         | Global       | **100 req/min** por IP |

Status code al exceder: `429 Too Many Requests`.

## Mensajería — eventos publicados por `interview-api`

Registrados en `SharedContracts/Events/` y publicados vía MassTransit:

| Evento                   | Cuándo                                       | Consumidores (futuros) |
|--------------------------|----------------------------------------------|------------------------|
| `EntrevistaIniciada`     | `POST /api/interviews` tras crear la sesión  | MS4 (Voz), MS5 (Inmersión) |
| `RespuestaRecibida`      | `POST /api/interviews/{id}/messages`         | MS4 (análisis en tiempo real) |
| `SesionFinalizada`       | `POST /api/interviews/{id}/end`              | MS4/MS5, reportes |
| `ScrapingDatosNuevos`    | *futuro*, publicado por Scraping_module      | — |
| `RagProcesamientoCompletado` | *futuro*, publicado por RAG worker        | — |
| `VozTranscripcion`       | *contrato congelado*, MS4                    | — |
| `IaEvaluacionLista`      | *contrato congelado*, MS5                    | — |

Si el compose no expone RabbitMQ (por ejemplo, ejecución local sin docker),
el backend usa un `NullPublishEndpoint` que descarta los eventos con
un log en nivel Debug — la API arranca sin broker.

## Bases de datos

`sqlserver-init` crea al arrancar:

- **`UsersDB`** — esquema completo (Roles, Usuarios, RefreshTokens,
  AuditLogs, LoginAttempts, InterviewSessions, InterviewMessages,
  vista `vw_UsuariosActivos`) más el usuario admin seed
  (`admin@sistema.com` / `Admin123!`).
- **`InterviewSimulator`** — base de datos vacía. Las tablas
  (`ScrapedSources`, `ScrapedQuestions`, `ScrapedDocuments`,
  `BehavioralQuestions`, `EvaluationCriteria`, `RedFlags`,
  `ScrapingJobs`, `ProcessingStatuses`) son materializadas por
  EF Core (`ScrapingDbContext` / `ProcessingDbContext`) cuando
  `scraping-worker` y `rag-worker` arrancan — fuente única de
  verdad del esquema, sin drift.

## Desarrollo

### Tests del backend (Interview_TT)

```bash
# Contenedorizado (profile test del compose interno)
cd Interview_TT
docker compose --profile test up --build

# Local (requiere .NET 8 SDK)
cd Interview_TT/Interview_Base.Tests
dotnet test
```

### Tests del frontend

```bash
cd Interview_TT/users-web
npx vitest run
```

### Levantar solo un prototipo

Los composes internos (`Interview_TT/docker-compose.yml` y
`Scraping_module/docker-compose.yml`) siguen siendo funcionales y útiles
para desarrollo aislado. Usa el compose unificado de la raíz para
reproducir el entorno integrado completo.

## Restricciones importantes

- **Ollama corre dentro del compose**, no en el host. Las vars
  `Ollama__BaseUrl` y `Qdrant__BaseUrl` de `interview-api` apuntan a los
  nombres de servicio Docker (`http://ollama:11434`, `http://qdrant:6333`),
  **no** a `host.docker.internal`.
- **JWT secret único**: `JWT_SECRET` en `.env` es consumido por
  `api-gateway` e `interview-api` (ambos validan/emiten con el mismo
  secret). Para rotarlo basta con cambiar la variable.
- **CORS lo maneja el gateway.** El backend sólo habilita CORS si
  `ASPNETCORE_ENVIRONMENT=Standalone` (modo compose interno).
- **Las MS4 (Voz) y MS5 (Inmersión) no están implementadas.** Sus
  contratos de eventos están congelados en `src/SharedContracts/`
  para cuando se construyan.

## LLM y configuración del modelo

El backend usa **Qwen 2.5 7B** por defecto (vía Ollama, corriendo localmente con GPU).
Es un modelo open source que rinde mejor que Llama 3.1 8B en instruction following y
español. Cabe en 8 GB de VRAM.

### Cómo funciona la entrevista

La entrevista sigue una estructura determinista de **12 turnos** definida server-side:

```
T1            → Apertura (warm-up conversacional)
T2-T6         → Bloque conductual (5 preguntas STAR random de la BD)
T7-T11        → Bloque técnico (5 temas técnicos del RAG/Qdrant)
T12           → Cierre con marcador [FIN_ENTREVISTA]
```

Las 5 preguntas conductuales se sortean aleatoriamente de las 50 en
`BehavioralQuestions` (muestreo estratificado por categoría). Las 10 técnicas
del contexto vienen del Qdrant (rerankeadas por relevancia con un LLM).

### Cambiar el modelo

```bash
# 1. Descargar el modelo nuevo (queda cacheado en el volumen ollama_data)
docker exec is_ollama ollama pull qwen2.5:14b

# 2. Cambiar la env var en .env
sed -i 's|^OLLAMA_CHAT_MODEL=.*|OLLAMA_CHAT_MODEL=qwen2.5:14b|' .env

# 3. Recrear el contenedor de la API (sin --build)
docker compose up -d interview-api

# 4. Verificar
docker exec is_interview_api env | grep Ollama__Model
```

Modelos probados que caben en 8 GB VRAM: `qwen2.5:7b` (recomendado), `llama3.1:8b`,
`gemma2:9b`, `hermes-3:llama-3.1-8b`. Para 14B+ necesitas GPU con ≥10 GB VRAM o
aceptar offload a CPU (más lento).

### Variables relacionadas

| Variable                  | Default       | Notas |
|---------------------------|---------------|-------|
| `OLLAMA_CHAT_MODEL`       | `qwen2.5:7b`  | Modelo de chat |
| `OLLAMA_EMBED_MODEL`      | `nomic-embed-text` | Embeddings (768 dims) |
| `OLLAMA_NUM_CTX`          | `16384`       | Ventana de contexto. Subir a 32768 si se desborda en entrevistas largas |
