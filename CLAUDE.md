# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

> **Authoritative reference:** `PROJECT_DOCUMENTATION.md` (kept in sync with the running system). This file is a short pointer; when details disagree, trust `PROJECT_DOCUMENTATION.md`.

## Repository Overview

Unified monorepo for **InterviewSimulator**, a technical-interview simulation platform. A single root `docker-compose.yml` orchestrates everything on the `interview-network` bridge, and a single root `InterviewSimulator.sln` contains **all 18 .NET projects** (Gateway + SharedContracts + Interview_Base + its xUnit tests + 5 Scraping + 7 RAG + 2 Scraping/RAG xUnit tests), grouped into solution folders `00_Gateway`, `01_Shared`, `02_Interview_TT`, `03_Scraping_module`:

- **Interview_TT/** — Full-stack app
  - `Interview_Base/` — ASP.NET Core 8 API (auth, users, audit, live interview + evaluation). 101 xUnit tests.
  - `users-web/` — React 19 + Vite 7 + Tailwind v4 SPA. 31 Vitest tests.
- **Scraping_module/** — Data pipeline (run **on demand** via compose profile `pipeline`)
  - `src/InterviewSimulator.Scraping.*` — 5 projects (Core/Data/Classifier/Scrapers/Worker), 30+ site scrapers.
  - `src/InterviewSimulator.RAG.*` — 7 projects (Core/Data/Processing/Embedding/VectorStore/Retrieval/Worker).
- **src/ApiGateway/** — YARP reverse proxy (port 5000, network alias `backend`). Centralizes JWT validation, CORS, rate limiting (100/min global, 20/min on `/api/auth/login`), health checks.
- **src/SharedContracts/** — MassTransit event records: `EntrevistaIniciada`, `RespuestaRecibida`, `SesionFinalizada`.

Interview_TT is **already integrated** with the knowledge base: `InterviewService` pulls technical questions from Qdrant (via `QdrantSearchClient` Scroll API, 4× over-fetch + shuffle) and behavioral questions from SQL (`BehavioralQuestions`, 50 seed rows). The legacy static bank (`QuestionBank.cs` / `QuestionsController`) is no longer on the interview path.

**LLM-based re-ranking (abril 2026):** `IChunkReranker` / `LlmReranker` post-processes Qdrant results before they enter the system prompt. `ConfigureInterviewAsync` asks Qdrant for `topK × PoolMultiplier` candidates (default 4×), then a single LLM call (`qwen2.5:7b` by default) ranks them 1-based-index-JSON-style. Configurable via `Interview:Reranking:Enabled` (default `true`), `Interview:Reranking:PoolMultiplier` (default `4`), `Interview:Reranking:MaxChunkChars` (default `300`). On LLM failure / invalid JSON it degrades to original Qdrant order — never breaks the interview. Adds ~1 extra Ollama call per interview configure (~5–10s).

**Block-structured interview (abril 2026):** the interview is driven by a deterministic schedule in `InterviewService.cs`: T1 opener (warm-up), T2-T6 conductual block (5 forced behaviorals from `ContextoRecuperado`), T7-T11 technical block (5 forced "do a NEW technical topic" instructions, LLM picks from the 10 reranked techs in its context), T12 forced closure with `[FIN_ENTREVISTA]`. Server-side enforcement is necessary because 7B-class LLMs don't follow numerical quotas reliably from prompt alone. The forced instruction is appended to the END of the main system prompt (not as a trailing system message — that pattern caused Llama 3.1 to emit EOS immediately, verified in logs). Closure detection has 3 layers: tolerant regex matching variants like `**FIN_ENTREVISTA**`, `(Fin_Entrevista)`, etc.; `LooksLikeFarewell` auto-marker for natural farewells; and the manual "Finalizar" button in the UI.

**LLM resilience (abril 2026):** `SendMessageAsync` calls Ollama with 3-attempt escalating retry: (1) full input, (2) without forced injection, (3) with history truncated to last 6 messages. If all 3 return empty, the candidate's just-persisted message is deleted (`DeleteMessageByOrdenAsync`) so the frontend can retry without producing a duplicate. `OllamaRequest.Model`, `OllamaOptions.Temperature/MaxTokens/NumCtx` are nullable so `OLLAMA_CHAT_MODEL` env var actually overrides (was a real bug — literal default made the override silently never fire). `num_ctx=16384` (configurable via `OLLAMA_NUM_CTX`) is essential since the system prompt is ~7-8K tokens and the default 2048 truncates silently mid-conversation.

**Profile-driven interviews (Fases 1–4 — abril 2026):** the interview flow is now driven by a catalog of **25 IT profiles across 9 areas**, each with its own stack (`ITArea` / `ITProfile` / `Technology` / `ProfileTechnology` / `ProfileLevel` / `ProfileCertification`), seeded at API startup by `ITProfileSeederHostedService`. The new primary flow is **`POST /api/interviews/configure`** with `{ profileId, level, selectedTechnologyIds[] }`; the legacy `POST /api/interviews` is kept for backward compat. `QdrantSearchClient` supports OR-filtering over multiple techs (Qdrant `should` clause). `InterviewService.BuildSystemPromptForProfile` enriches the prompt with profile + level + techs and emits an explicit "cross-tech questions" instruction when ≥2 techs are selected. Admin-only `GET /api/technologies/scraping-status` (`[Authorize(Roles = "Admin")]`) reports per-technology document counts joining `Technologies` with `ScrapedQuestions`. Scraping/RAG remain **offline**, run on demand with `--profile pipeline`; the interview flow never triggers scraping. The Scraping Worker is now catalog-aware: `ScrapingSettings.CatalogReconciliation` supports `IncludeTechnologies`/`ExcludeTechnologies` post-classification filters, and on completion `CatalogReconciler` runs a cross-DB `UPDATE` against `UsersDB.Technologies` (`IsScraped=1, LastScrapedAt=GETUTCDATE()` for every tech seen in `ScrapedQuestions`) — requires `ConnectionStrings__UsersConnection` which is already wired in `docker-compose.yml`.

## Build & Run Commands

All commands run from the repo root (`/home/angel/InterviewSimulator`).

```bash
# First-time setup
cp .env.example .env   # SA_PASSWORD, JWT_SECRET, OLLAMA_*, RABBITMQ_* — no OpenAI key needed

# Start everything (infra + app). Workers are NOT started.
docker compose up -d --build
# Frontend:    http://localhost:3000
# Gateway:     http://localhost:5000
# Swagger:     http://localhost:5240/swagger
# Qdrant UI:   http://localhost:6333/dashboard
# RabbitMQ UI: http://localhost:15672  (guest/guest)
# Default admin: admin@sistema.com / Admin123!

# Stop WITHOUT deleting volumes (preserves SQL, Ollama models, Qdrant, RabbitMQ state)
docker compose down
# NEVER run: docker compose down -v   ← wipes data volumes

# Rebuild a single service
docker compose up -d --build interview-api

# Run the data pipeline on demand (workers are behind the `pipeline` profile)
docker compose --profile pipeline up scraping-worker
docker compose --profile pipeline up rag-worker       # run AFTER scraping

# Backend only (manual, without Docker)
cd Interview_TT/Interview_Base && dotnet run          # http://localhost:5240

# Frontend only (manual)
cd Interview_TT/users-web && npm install && npm run dev   # http://localhost:3000, proxies /api → :5240
```

### Tests

```bash
# Everything at once (all 3 .NET test projects) via the root solution
dotnet test InterviewSimulator.sln
dotnet build InterviewSimulator.sln   # restore + compile every project

# Single class across the whole sln
dotnet test InterviewSimulator.sln --filter "FullyQualifiedName~AuthServiceTests"

# Or target an individual test project
dotnet test Interview_TT/Interview_Base.Tests                          # 101 backend xUnit tests
dotnet test Scraping_module/tests/InterviewSimulator.Scraping.Tests.Unit
dotnet test Scraping_module/tests/InterviewSimulator.RAG.Tests.Unit

# Frontend (31 Vitest tests)
cd Interview_TT/users-web
npx vitest run
npx vitest run src/test/Login.test.jsx
npx vitest                 # watch mode
npm run lint
```

## Architecture

```
Browser → Nginx :3000 (serves SPA, proxies /api/*)
        → YARP Gateway :5000 (JWT, CORS, rate limit, health, ActivityTimeout=5min for /end)
        → Interview API :8080 (exposed as :5240)
            ├── SQL Server :1433   (UsersDB + InterviewSimulator)
            ├── Qdrant :6333/:6334 (collection "interview_questions")
            ├── Ollama :11434      (qwen2.5:7b chat, nomic-embed-text embeddings)
            └── RabbitMQ :5672/:15672 (MassTransit events)
```

**Interview_TT backend layers:** Controllers → Services → Repositories → EF Core (`UsersDbContext`). DI wired in `Extensions/ServiceExtensions.cs`.

- **Auth:** JWT Bearer + rotating refresh tokens, BCrypt WorkFactor 11, lockout after 5 attempts / 30 min. ClockSkew = 0 on the API, 30 s on the gateway.
- **Middleware:** `ExceptionHandlingMiddleware` → `AuditMiddleware` (writes to `AuditLogs`).
- **Validation:** FluentValidation on all DTOs.
- **Response envelope:** every endpoint returns `ApiResponseDto<T>` = `{ success, message, data, errors }`.
- **Interview orchestration (`InterviewService.cs`):**
  1. `QdrantSearchClient` (Scroll + filters by category/difficulty/technology — OR over multiple techs, over-fetch ×4 + shuffle for variety)
  2. `LlmReranker` (single Ollama call with temp 0.0, reorders 40 candidates → top 10)
  3. `BehavioralQuestionProvider` (random stratified sample: 1 per category → 5 random total from SQL)
  4. Builds a Spanish system prompt via `BuildSystemPromptForProfile` (warm-up opener + 5 conductual block + 5 technical block + closure)
  5. `ConfigureInterviewAsync` sends `[system, kickoff_user]` to Ollama for the opener (kickoff is synthetic, not persisted — prevents Llama from collapsing to "generic assistant" mode)
  6. `SendMessageAsync` injects forced turn instructions per the schedule (T2-T6 conductual, T7-T11 technical, T12 closure) into the END of the system prompt; calls Ollama with 3-attempt escalating retry; detects closure via tolerant regex or `LooksLikeFarewell` auto-marker
  7. `OllamaClient` → `qwen2.5:7b` by default (chat temp 0.7 / eval temp 0.3 / reranker temp 0.0, `num_ctx=16384`, HttpClient timeout 120 s)
  8. Persists `InterviewSession` + `InterviewMessage`; uses `CreateExecutionStrategy` for transactional creates (required because `EnableRetryOnFailure` blocks user-initiated transactions); publishes events via `PublishSafeAsync` (falls back to `NullPublishEndpoint` if RabbitMQ is absent)
  9. `EndInterviewAsync` returns strict JSON (3 parse retries + fallback payload), idempotent on already-finalized sessions

**Frontend:** `AuthContext` holds JWT + refresh tokens; Axios interceptor auto-refreshes on 401. `ProtectedRoute` guards by auth + role. Interview pages: `InterviewSetup` → `InterviewChat` → `InterviewResults` + `InterviewHistory`. `startInterview`, `configureInterview`, and `sendMessage` use `timeout: 120000` to tolerate Ollama cold start; `endInterview` uses `timeout: 300000` (5 min) since the evaluation prompt is large and can take 1-3 min.

**Scraping_module (only runs with `--profile pipeline`):**
- **Scraping:** `BaseScraper` (HtmlAgilityPack, language filter es/en rejecting pt, SHA-256 dedup fingerprint, rate limit, UA rotation) + 30+ concrete scrapers + `ScrapingOrchestrator` → writes `ScrapedQuestions`, `ScrapedDocuments`, `ScrapingJobs` to `InterviewSimulator` DB.
- **RAG:** `HtmlTextCleaner` → smart chunk router (`InterviewQuestionChunker` for Q&A, `RecursiveTextChunker` ~750 tokens for docs) → metadata enrichment → **Ollama embeddings via the OpenAI-compatible shim** at `http://ollama:11434/v1` using `nomic-embed-text` → Qdrant upsert. Polly retry + circuit breaker. Per-question state in `ProcessingStatuses`.

## Data & Databases

Two SQL Server 2022 databases on **one instance**, schema bootstrapped by `docker/init-all-databases.sql` (EF Core `EnsureCreated` is intentionally skipped because the DB pre-exists):

- **UsersDB** — `Roles`, `Usuarios`, `RefreshTokens`, `LoginAttempts`, `AuditLogs`, `InterviewSessions`, `InterviewMessages`, view `vw_UsuariosActivos`.
- **InterviewSimulator** — `ScrapedSources`, `ScrapedQuestions`, `ScrapedDocuments`, `ScrapingJobs`, `ProcessingStatuses`, `BehavioralQuestions` (50 seed rows).

**Qdrant** collection `interview_questions`: **29,371 vectors, 768 dims, Cosine** (nomic-embed-text — *not* OpenAI 1536). Stored as a bind mount at `./data/qdrant/` (~640 MB, migrated from a prior Windows run).

## Key Configuration

- Secrets live in the **root `.env`** (one file for all services): `SA_PASSWORD`, `JWT_SECRET`, `JWT_ISSUER/AUDIENCE/EXPIRATION_MINUTES/REFRESH_DAYS`, `SECURITY_MAX_LOGIN_ATTEMPTS`, `SECURITY_LOCKOUT_MINUTES`, `OLLAMA_CHAT_MODEL=qwen2.5:7b` (drop-in alternatives: `llama3.1:8b`, `gemma2:9b`), `OLLAMA_EMBED_MODEL=nomic-embed-text`, `OLLAMA_NUM_CTX=16384`, `RABBITMQ_USER/PASSWORD`, port overrides. **No `OPENAI_API_KEY` is required** — embeddings go through Ollama's OpenAI-compatible endpoint.
- `appsettings.json` per service; Docker overrides via environment variables in `docker-compose.yml`.
- `ScrapingSettings` controls enabled scrapers, rate limits, and cron (`0 3 * * *` when auto-scheduled).
- `RagPipeline` controls chunk sizes, batch size, similarity threshold.

## Language & Conventions

- Backend identifiers, comments, and DB columns are in **Spanish** (`Nombre`, `FechaCreacion`, `Activo`, `Usuarios`, `RefreshTokens`, …).
- README and docs are in Spanish; API paths are in English (`/api/auth/login`, `/api/users`, `/api/interviews`, `/api/questions`, `/api/audit`).
- Scraper language filter accepts `es` and `en`, rejects `pt`.

## Operational Notes

- **Never** run `docker compose down -v` — it erases SQL, Ollama models, and RabbitMQ volumes (Qdrant is a bind mount but the rest is irreversible).
- Workers are gated behind the `pipeline` profile precisely so `docker compose up` never kicks off 30 scrapers by accident.
- First call to Ollama after boot takes 60+ s while the model loads — 120 s timeouts on both ends are intentional. After switching `OLLAMA_CHAT_MODEL` you'll see another cold start as the new model loads.
- `EndInterviewAsync` (evaluation) can take 1-3 min on small GPUs; YARP cluster `interview-api` has `HttpRequest.ActivityTimeout: 5min` and frontend `endInterview` has `timeout: 300000` to avoid spurious 504s.
- `num_ctx=16384` is REQUIRED. Default Ollama `num_ctx=2048` silently truncates the system prompt (~7-8K tokens), causing the LLM to "forget" rules mid-interview and produce repeated/incoherent questions.
- Without RabbitMQ, MassTransit falls back to `NullPublishEndpoint` + `PublishSafeAsync`, so missing broker never breaks the interview flow.
- Health endpoints on gateway and API: `/health`, `/health/ready`, `/health/live`.
- To swap LLM model: `sed -i 's|^OLLAMA_CHAT_MODEL=.*|OLLAMA_CHAT_MODEL=<new>|' .env && docker compose up -d interview-api` (no `--build` needed, just env var change). For brand new models, first `docker exec is_ollama ollama pull <model>`.
