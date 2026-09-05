# Diccionario de Datos — Bases de Datos InterviewSimulator

> Documento extraído **directamente de la BD en ejecución** (SQL Server 2022) el 2026-05-08.
> Refleja el esquema real, no el código fuente. Filas actuales al momento de generación.

El sistema usa **dos bases de datos** sobre una única instancia de SQL Server, más una **base vectorial Qdrant** (sólo embeddings, no relacional). Se documentan las tres.

---

## Tabla de contenidos

1. [Visión general](#1-vision-general)
2. [UsersDB](#2-usersdb) — 14 tablas + 1 vista (autenticación, auditoría, entrevistas, catálogo de perfiles)
3. [InterviewSimulator](#3-interviewsimulator) — 9 tablas (datos scrapeados + RAG + preguntas conductuales)
4. [Catálogo de enumeraciones](#4-catalogo-de-enumeraciones) — significado numérico de columnas tipo `INT` que codifican enums
5. [Relaciones (Foreign Keys)](#5-relaciones-foreign-keys)
6. [Qdrant — colección vectorial](#6-qdrant--coleccion-vectorial)

---

## 1. Visión general

| Base de datos | Motor | Propósito | Tablas | Filas totales (snapshot) |
|---------------|-------|-----------|--------|--------------------------|
| `UsersDB` | SQL Server 2022 | Autenticación, usuarios, auditoría, sesiones de entrevista, catálogo de perfiles de TI | 14 + 1 vista | ~1,500 |
| `InterviewSimulator` | SQL Server 2022 | Datos del pipeline de scraping, estado de procesamiento RAG, banco de preguntas conductuales | 9 | ~44,000 |
| `interview_questions` | Qdrant | Embeddings vectoriales (768 dims, métrica coseno) para RAG | 1 colección | 29,371 vectores |

**Convenciones de nomenclatura:**
- `UsersDB` usa identificadores en **español** (`Nombre`, `FechaCreacion`, `Activo`, `Usuarios`).
- `InterviewSimulator` usa identificadores en **inglés** (`Name`, `CreatedAt`, `IsActive`, `ScrapedQuestions`).
- `Id` siempre es la PK; cuando es entero la columna es `IDENTITY(1,1)`. GUIDs usan `UNIQUEIDENTIFIER` con `DEFAULT NEWID()`.
- `nvarchar(MAX)` se usa para texto largo libre (prompts, respuestas, JSON serializado).

---

## 2. UsersDB

Base de datos transaccional principal. La crea el script `docker/init-all-databases.sql` al primer arranque del contenedor SQL Server.

### 2.1 `Roles` — Roles de usuario

Catálogo cerrado de roles. Sembrado con `Admin` y `User`.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `Nombre` | `NVARCHAR(50)` | NO | — | Nombre único del rol (`UQ_Roles_Nombre`) |
| 3 | `Descripcion` | `NVARCHAR(200)` | SI | — | Descripción del rol |

**PK:** `Id` — **Únicos:** `Nombre` — **Filas:** 2

---

### 2.2 `Usuarios` — Usuarios del sistema

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `UNIQUEIDENTIFIER` | NO | `NEWID()` | PK |
| 2 | `Nombre` | `NVARCHAR(100)` | NO | — | Nombre completo |
| 3 | `Email` | `NVARCHAR(255)` | NO | — | Email único (`UQ_Usuarios_Email`) |
| 4 | `PasswordHash` | `NVARCHAR(500)` | NO | — | Hash BCrypt (work factor 11) |
| 5 | `RolId` | `INT` | NO | — | FK → `Roles.Id` |
| 6 | `Activo` | `BIT` | NO | `1` | Cuenta habilitada |
| 7 | `Bloqueado` | `BIT` | NO | `0` | Bloqueado por exceso de intentos |
| 8 | `FechaCreacion` | `DATETIME` | NO | `GETDATE()` | Alta del registro |
| 9 | `FechaActualizacion` | `DATETIME` | SI | — | Última edición |
| 10 | `UltimoAcceso` | `DATETIME` | SI | — | Último login exitoso |
| 11 | `IntentosLogin` | `INT` | NO | `0` | Contador de intentos fallidos consecutivos |
| 12 | `FechaBloqueo` | `DATETIME` | SI | — | Marca temporal del bloqueo activo |

**PK:** `Id` — **Únicos:** `Email` — **FK:** `RolId → Roles.Id` — **Filas:** 2

---

### 2.3 `RefreshTokens` — Tokens de refresco rotatorios

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `UsuarioId` | `UNIQUEIDENTIFIER` | NO | — | FK → `Usuarios.Id` (CASCADE DELETE) |
| 3 | `Token` | `NVARCHAR(500)` | NO | — | Valor opaco del refresh token |
| 4 | `FechaExpiracion` | `DATETIME` | NO | — | Fecha de caducidad |
| 5 | `FechaCreacion` | `DATETIME` | NO | `GETDATE()` | Emisión |
| 6 | `Revocado` | `BIT` | NO | `0` | Marcado por logout o rotación |
| 7 | `FechaRevocacion` | `DATETIME` | SI | — | Cuándo se revocó |
| 8 | `ReemplazadoPor` | `NVARCHAR(500)` | SI | — | Token nuevo que sustituyó a éste (cadena de rotación) |
| 9 | `DireccionIP` | `NVARCHAR(50)` | SI | — | IP del cliente que lo emitió |
| 10 | `UserAgent` | `NVARCHAR(500)` | SI | — | UA del cliente |

**Filas:** 23

---

### 2.4 `AuditLogs` — Auditoría de operaciones sensibles

Llenada por `AuditMiddleware` en cada request autenticado mutador.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `BIGINT IDENTITY` | NO | — | PK |
| 2 | `UsuarioId` | `UNIQUEIDENTIFIER` | SI | — | FK → `Usuarios.Id` (SET NULL al borrar) |
| 3 | `Accion` | `NVARCHAR(100)` | NO | — | Verbo lógico (`Login`, `CreateUser`, `EndInterview`, etc.) |
| 4 | `Entidad` | `NVARCHAR(100)` | SI | — | Tipo de entidad afectada |
| 5 | `EntidadId` | `NVARCHAR(100)` | SI | — | Id de la entidad (string genérico) |
| 6 | `ValoresAnteriores` | `NVARCHAR(MAX)` | SI | — | JSON con estado previo |
| 7 | `ValoresNuevos` | `NVARCHAR(MAX)` | SI | — | JSON con estado posterior |
| 8 | `DireccionIP` | `NVARCHAR(50)` | SI | — | IP del cliente |
| 9 | `UserAgent` | `NVARCHAR(500)` | SI | — | UA del cliente |
| 10 | `Fecha` | `DATETIME` | NO | `GETDATE()` | Marca temporal |

**Filas:** 349

---

### 2.5 `LoginAttempts` — Intentos de login (exitosos y fallidos)

Sustenta lockout y forensia.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `BIGINT IDENTITY` | NO | — | PK |
| 2 | `Email` | `NVARCHAR(255)` | NO | — | Email tecleado (puede no existir) |
| 3 | `Exitoso` | `BIT` | NO | — | Resultado del intento |
| 4 | `DireccionIP` | `NVARCHAR(50)` | SI | — | IP del cliente |
| 5 | `UserAgent` | `NVARCHAR(500)` | SI | — | UA del cliente |
| 6 | `MensajeError` | `NVARCHAR(500)` | SI | — | Motivo del fallo |
| 7 | `Fecha` | `DATETIME` | NO | `GETDATE()` | Marca temporal |

**Filas:** 20

---

### 2.6 `vw_UsuariosActivos` — Vista de usuarios activos

Vista de sólo lectura que une `Usuarios` con `Roles` filtrando `Activo = 1`.

| # | Columna | Tipo | Origen |
|---|---------|------|--------|
| 1 | `Id` | `UNIQUEIDENTIFIER` | `Usuarios.Id` |
| 2 | `Nombre` | `NVARCHAR(100)` | `Usuarios.Nombre` |
| 3 | `Email` | `NVARCHAR(255)` | `Usuarios.Email` |
| 4 | `Rol` | `NVARCHAR(50)` | `Roles.Nombre` |
| 5 | `Activo` | `BIT` | `Usuarios.Activo` |
| 6 | `FechaCreacion` | `DATETIME` | `Usuarios.FechaCreacion` |
| 7 | `UltimoAcceso` | `DATETIME` | `Usuarios.UltimoAcceso` |

---

### 2.7 `InterviewSessions` — Sesiones de entrevista

Cada simulación de entrevista que un candidato inicia genera una fila aquí.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `UNIQUEIDENTIFIER` | NO | `NEWID()` | PK |
| 2 | `UsuarioId` | `UNIQUEIDENTIFIER` | NO | — | FK → `Usuarios.Id` (CASCADE DELETE) |
| 3 | `TipoEntrevista` | `NVARCHAR(20)` | NO | — | `tecnica` / `conductual` / `mixta` |
| 4 | `Tecnologia` | `NVARCHAR(50)` | SI | — | Legacy: tecnología principal (modo single-tech) |
| 5 | `Nivel` | `NVARCHAR(20)` | NO | — | `Junior` / `Mid` / `Senior` |
| 6 | `Estado` | `NVARCHAR(20)` | NO | `'EnCurso'` | `EnCurso` / `Finalizada` / `Cancelada` |
| 7 | `SystemPrompt` | `NVARCHAR(MAX)` | NO | — | Prompt completo construido al inicio |
| 8 | `ContextoRecuperado` | `NVARCHAR(MAX)` | SI | — | Top-K resultados de Qdrant + behaviorals (JSON) |
| 9 | `FechaInicio` | `DATETIME` | NO | `GETDATE()` | Inicio de la sesión |
| 10 | `FechaFin` | `DATETIME` | SI | — | Cierre |
| 11 | `EvaluacionJson` | `NVARCHAR(MAX)` | SI | — | Resultado JSON estricto al finalizar |
| 12 | `DuracionMinutos` | `INT` | NO | `30` | Duración objetivo (no real) |
| 13 | `ITProfileId` | `INT` | SI | — | FK → `ITProfiles.Id` (SET NULL). Modo profile-driven (Fase 2) |

**Índices:** `IX_InterviewSessions_UsuarioId`, `IX_InterviewSessions_Estado`
**Filas:** 23

---

### 2.8 `InterviewMessages` — Turnos de la conversación

Cada mensaje del chat (sistema, usuario, asistente) ordenado.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `BIGINT IDENTITY` | NO | — | PK |
| 2 | `SessionId` | `UNIQUEIDENTIFIER` | NO | — | FK → `InterviewSessions.Id` (CASCADE DELETE) |
| 3 | `Rol` | `NVARCHAR(20)` | NO | — | `system` / `user` / `assistant` |
| 4 | `Contenido` | `NVARCHAR(MAX)` | NO | — | Texto del mensaje |
| 5 | `Orden` | `INT` | NO | — | Posición secuencial dentro de la sesión |
| 6 | `FechaCreacion` | `DATETIME` | NO | `GETDATE()` | Marca temporal |

**Índice compuesto:** `IX_InterviewMessages_SessionId_Orden (SessionId, Orden)`
**Filas:** 399

---

### 2.9 `InterviewSessionTechnologies` — Junction sesión ↔ tecnologías

Permite múltiples tecnologías por entrevista (Fase 2 — interview multi-tech).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `InterviewSessionId` | `UNIQUEIDENTIFIER` | NO | — | FK → `InterviewSessions.Id` (CASCADE DELETE) |
| 2 | `TechnologyId` | `INT` | NO | — | FK → `Technologies.Id` (CASCADE DELETE) |

**PK compuesta:** `(InterviewSessionId, TechnologyId)`
**Filas:** 37

---

### 2.10 `ITAreas` — Áreas de TI

Catálogo cerrado de 9 áreas profesionales (Desarrollo, Datos e IA, DevOps/Cloud/SRE, Ciberseguridad, Redes e Infraestructura, QA/Testing, ERP/Consultoría, Gestión y Producto, UX/UI Design).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `Name` | `NVARCHAR(100)` | NO | — | Nombre único (`UQ_ITAreas_Name`) |
| 3 | `ColorHex` | `NVARCHAR(7)` | NO | — | Color hex (`#rrggbb`) para UI |

**Filas:** 9

---

### 2.11 `ITProfiles` — Perfiles profesionales

25 perfiles seedeados (Frontend Developer, Backend Developer, Data Engineer, etc.).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `Name` | `NVARCHAR(150)` | NO | — | Nombre del perfil |
| 3 | `Icon` | `NVARCHAR(10)` | NO | — | Reservado para ícono visual (actualmente vacío) |
| 4 | `Description` | `NVARCHAR(1000)` | NO | — | Descripción breve |
| 5 | `ITAreaId` | `INT` | NO | — | FK → `ITAreas.Id` (NO ACTION) |

**Únicos compuestos:** `(ITAreaId, Name)`
**Índice:** `IX_ITProfiles_ITAreaId`
**Filas:** 25

---

### 2.12 `Technologies` — Catálogo de tecnologías

Tecnologías reutilizables a través de los perfiles (208 entradas: lenguajes, frameworks, BBDD, cloud, herramientas).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `Name` | `NVARCHAR(100)` | NO | — | Nombre único (`UQ_Technologies_Name`) |
| 3 | `Category` | `NVARCHAR(50)` | NO | — | `Language`, `Framework`, `Database`, `Cloud`, `Tool`, `Concept`, etc. |
| 4 | `ScrapingKeywords` | `NVARCHAR(1000)` | SI | — | Palabras clave separadas por coma para el scraper |
| 5 | `IsScraped` | `BIT` | NO | `0` | Hay contenido indexado para esta tech |
| 6 | `LastScrapedAt` | `DATETIME` | SI | — | Última vez que el scraper la procesó |

**Filas:** 208

---

### 2.13 `ProfileTechnologies` — Junction perfil ↔ tecnología

Asocia tecnologías a un perfil distinguiendo *core* vs *complementaria*.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `ITProfileId` | `INT` | NO | — | FK → `ITProfiles.Id` (CASCADE DELETE) |
| 2 | `TechnologyId` | `INT` | NO | — | FK → `Technologies.Id` (CASCADE DELETE) |
| 3 | `IsCore` | `BIT` | NO | `0` | Pilar fundamental del perfil |
| 4 | `MinLevel` | `INT` | NO | `0` | Nivel mínimo para incluirla (0=Junior, 1=Mid, 2=Senior) |

**PK compuesta:** `(ITProfileId, TechnologyId)`
**Índice:** `IX_ProfileTechnologies_TechnologyId`
**Filas:** 331

---

### 2.14 `ProfileLevels` — Niveles disponibles por perfil

Indica qué niveles ofrece cada perfil (no todos los perfiles son Junior).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `ITProfileId` | `INT` | NO | — | FK → `ITProfiles.Id` (CASCADE DELETE) |
| 3 | `Level` | `INT` | NO | — | `0`=Junior, `1`=Mid, `2`=Senior |

**Únicos compuestos:** `(ITProfileId, Level)`
**Filas:** 67

---

### 2.15 `ProfileCertifications` — Certificaciones recomendadas

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `ITProfileId` | `INT` | NO | — | FK → `ITProfiles.Id` (CASCADE DELETE) |
| 3 | `Name` | `NVARCHAR(200)` | NO | — | Nombre de la certificación (p. ej. "AWS Solutions Architect") |

**Índice:** `IX_ProfileCertifications_ITProfileId`
**Filas:** 79

---

## 3. InterviewSimulator

Base de datos de soporte para el pipeline de scraping/RAG y el banco de preguntas conductuales. La crea el script de inicialización; las tablas las crea EF Core (`EnsureCreated`) cuando arranca el `scraping-worker`. Las tablas conductuales sí están en el script para que `interview-api` tenga datos disponibles desde el primer arranque, sin esperar al pipeline.

### 3.1 `ScrapedSources` — Fuentes de scraping

Catálogo de sitios web a scrapear (31 fuentes seedeadas: GitHub, blogs técnicos, plataformas educativas, etc.).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `Name` | `NVARCHAR(100)` | NO | — | Nombre único (`IX_ScrapedSources_Name`) |
| 3 | `BaseUrl` | `NVARCHAR(500)` | NO | — | URL base del sitio |
| 4 | `SourceType` | `INT` | NO | — | Tipo (ver enum `SourceType` §4.4) |
| 5 | `IsActive` | `BIT` | NO | `1` | Si participa en el scraping |
| 6 | `ScrapingFrequencyHours` | `INT` | NO | `24` | Cadencia recomendada (no obligatoria) |
| 7 | `LastScrapedAt` | `DATETIME2` | SI | — | Último run completado |
| 8 | `CreatedAt` | `DATETIME2` | NO | `SYSUTCDATETIME()` | Alta |
| 9 | `Notes` | `NVARCHAR(500)` | SI | — | Notas operativas |

**Filas:** 31

---

### 3.2 `ScrapedQuestions` — Preguntas técnicas extraídas

Núcleo del banco técnico. Cada fila es una pregunta única deduplicada por hash SHA-256.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `SourceId` | `INT` | NO | — | FK → `ScrapedSources.Id` (NO ACTION) |
| 3 | `QuestionText` | `NVARCHAR(2000)` | NO | — | Texto de la pregunta tal cual |
| 4 | `QuestionTextNormalized` | `NVARCHAR(2000)` | NO | — | Texto normalizado (lower, sin puntuación) para deduplicación |
| 5 | `Category` | `INT` | NO | — | Categoría (enum `QuestionCategory` §4.1) |
| 6 | `Subcategory` | `NVARCHAR(200)` | SI | — | Subcategoría libre |
| 7 | `DifficultyLevel` | `INT` | NO | — | Nivel (enum `DifficultyLevel` §4.3) |
| 8 | `Tags` | `NVARCHAR(500)` | SI | — | Tags coma-separados |
| 9 | `OriginalLanguage` | `NVARCHAR(10)` | NO | `'en'` | ISO 639-1 (sólo `es`/`en` aceptados) |
| 10 | `SourceUrl` | `NVARCHAR(1000)` | SI | — | URL canonical de origen |
| 11 | `AnswerText` | `NVARCHAR(MAX)` | SI | — | Respuesta cuando el sitio la incluye |
| 12 | `Technology` | `NVARCHAR(100)` | SI | — | Tecnología asociada (matching con `UsersDB.Technologies.Name`) |
| 13 | `RawContent` | `NVARCHAR(MAX)` | SI | — | Contenido HTML/MD crudo de respaldo |
| 14 | `IsActive` | `BIT` | NO | — | Excluida si `0` |
| 15 | `IsDuplicate` | `BIT` | NO | — | Marcada como duplicada del `DuplicateOfId` |
| 16 | `DuplicateOfId` | `INT` | SI | — | FK → `ScrapedQuestions.Id` (NO ACTION) self-ref |
| 17 | `HashFingerprint` | `NVARCHAR(64)` | NO | — | SHA-256 de `QuestionTextNormalized` (`IX_ScrapedQuestions_Hash` único) |
| 18 | `ScrapedAt` | `DATETIME2` | NO | — | Momento del scrape |
| 19 | `CreatedAt` | `DATETIME2` | NO | — | Inserción en BD |
| 20 | `UpdatedAt` | `DATETIME2` | SI | — | Última edición |

**Índices:** `Hash` (único), `Category`, `DifficultyLevel`, `Technology`
**Filas:** 4,764

---

### 3.3 `ScrapedDocuments` — Documentos largos (artículos, tutoriales, refs)

Contenido más extenso que las Q&A, chunked para RAG.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `SourceId` | `INT` | NO | — | FK → `ScrapedSources.Id` (NO ACTION) |
| 3 | `Title` | `NVARCHAR(500)` | NO | — | Título del documento |
| 4 | `Content` | `NVARCHAR(MAX)` | NO | — | Contenido limpio |
| 5 | `ContentNormalized` | `NVARCHAR(500)` | NO | — | Normalizado (truncado) para indexación de búsqueda |
| 6 | `Category` | `INT` | NO | — | Enum `ContentCategory` (§4.2) |
| 7 | `Subcategory` | `NVARCHAR(200)` | SI | — | Subcategoría libre |
| 8 | `Tags` | `NVARCHAR(1000)` | SI | — | Tags coma-separados |
| 9 | `SourceUrl` | `NVARCHAR(1000)` | NO | — | URL de origen |
| 10 | `SourceSite` | `NVARCHAR(200)` | NO | — | Dominio del sitio |
| 11 | `Language` | `NVARCHAR(10)` | NO | `'en'` | Idioma ISO |
| 12 | `ContentType` | `INT` | NO | — | Enum `ContentType` (§4.5) |
| 13 | `Difficulty` | `INT` | NO | — | Enum `DifficultyLevel` (§4.3) |
| 14 | `Technology` | `NVARCHAR(100)` | SI | — | Tecnología asociada |
| 15 | `WordCount` | `INT` | NO | `0` | Conteo de palabras |
| 16 | `ChunkIndex` | `INT` | NO | `0` | Posición del chunk dentro del documento padre |
| 17 | `ParentDocumentId` | `INT` | SI | — | FK → `ScrapedDocuments.Id` (NO ACTION) self-ref para chunks |
| 18 | `HashFingerprint` | `NVARCHAR(64)` | NO | — | SHA-256 (único) |
| 19 | `IsActive` | `BIT` | NO | — | Excluido si `0` |
| 20 | `IsDuplicate` | `BIT` | NO | — | Duplicado del `DuplicateOfId` |
| 21 | `DuplicateOfId` | `INT` | SI | — | FK self-ref |
| 22 | `ClassificationConfidence` | `FLOAT` | NO | `0` | Confianza del clasificador (0-1) |
| 23 | `ScrapedAt` | `DATETIME2` | NO | — | Momento del scrape |
| 24 | `CreatedAt` | `DATETIME2` | NO | — | Inserción en BD |
| 25 | `UpdatedAt` | `DATETIME2` | SI | — | Última edición |

**Índices:** `Hash` (único), `Category`, `ContentType`, `Difficulty`, `Technology`, `Language`, `SourceSite`, compuesto `(Category, Technology, Language)`
**Filas:** 34,058

---

### 3.4 `ScrapingJobs` — Histórico de runs del scraper

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `SourceId` | `INT` | NO | — | FK → `ScrapedSources.Id` (NO ACTION) |
| 3 | `StartedAt` | `DATETIME2` | NO | `SYSUTCDATETIME()` | Inicio |
| 4 | `FinishedAt` | `DATETIME2` | SI | — | Fin |
| 5 | `Status` | `INT` | NO | `0` | Enum `ScrapingStatus` (§4.6) |
| 6 | `QuestionsFound` | `INT` | NO | `0` | Total de Q&A vistas |
| 7 | `QuestionsNew` | `INT` | NO | `0` | Q&A nuevas (no duplicadas) |
| 8 | `DocumentsFound` | `INT` | NO | `0` | Total de docs vistos |
| 9 | `DocumentsNew` | `INT` | NO | `0` | Docs nuevos |
| 10 | `ErrorMessage` | `NVARCHAR(MAX)` | SI | — | Stack/mensaje de error |
| 11 | `CreatedAt` | `DATETIME2` | NO | `SYSUTCDATETIME()` | Alta |

**Índices:** `Status`, `StartedAt`
**Filas:** 131

---

### 3.5 `ProcessingStatuses` — Estado del pipeline RAG por pregunta

Una fila por pregunta cubierta por el RAG (relación 1:1 con `ScrapedQuestions`).

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `ScrapedQuestionId` | `INT` | NO | — | FK lógica → `ScrapedQuestions.Id` (único en `IX_ProcessingStatuses_QuestionId`) |
| 3 | `State` | `INT` | NO | — | Enum `ProcessingState` (§4.7) |
| 4 | `ChunksGenerated` | `INT` | NO | `0` | # chunks producidos |
| 5 | `EmbeddingModel` | `NVARCHAR(100)` | SI | — | Modelo usado (`nomic-embed-text`) |
| 6 | `QdrantCollectionName` | `NVARCHAR(100)` | SI | — | Colección destino (`interview_questions`) |
| 7 | `QdrantPointIds` | `NVARCHAR(MAX)` | SI | — | JSON array con los IDs en Qdrant |
| 8 | `ProcessedAt` | `DATETIME2` | SI | — | Cuándo terminó |
| 9 | `ErrorMessage` | `NVARCHAR(MAX)` | SI | — | Error |
| 10 | `RetryCount` | `INT` | NO | `0` | # reintentos (Polly) |
| 11 | `CreatedAt` | `DATETIME2` | NO | `SYSUTCDATETIME()` | Alta |
| 12 | `UpdatedAt` | `DATETIME2` | SI | — | Última edición |

**Índices:** `QuestionId` (único), `State`
**Filas:** 4,764

---

### 3.6 `BehavioralQuestions` — Banco de preguntas conductuales

50 preguntas seedeadas en español. Las consume `BehavioralQuestionProvider` con muestreo estratificado.

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `QuestionText` | `NVARCHAR(500)` | NO | — | Pregunta textual |
| 3 | `Category` | `NVARCHAR(100)` | NO | — | Categoría libre (`Liderazgo`, `Trabajo en equipo`, `Resolución de conflictos`, etc.) |
| 4 | `Competency` | `NVARCHAR(200)` | NO | — | Competencia evaluada |
| 5 | `EvaluationMethod` | `NVARCHAR(50)` | NO | `'STAR'` | Método (mayoría `STAR`) |
| 6 | `Difficulty` | `NVARCHAR(20)` | NO | `'Junior'` | `Junior`/`Mid`/`Senior` |
| 7 | `IsActive` | `BIT` | NO | `1` | Excluida si `0` |
| 8 | `CreatedAt` | `DATETIME2` | NO | `SYSUTCDATETIME()` | Alta |

**Índices:** `Category`, `Difficulty`, compuesto `(Category, Difficulty)`
**Filas:** 50

---

### 3.7 `EvaluationCriteria` — Criterios de evaluación por pregunta conductual

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `BehavioralQuestionId` | `INT` | NO | — | FK → `BehavioralQuestions.Id` (CASCADE DELETE) |
| 3 | `CriteriaText` | `NVARCHAR(500)` | NO | — | Criterio textual |
| 4 | `Weight` | `INT` | NO | `1` | Peso relativo |
| 5 | `OrderIndex` | `INT` | NO | — | Orden de presentación |

**Filas:** 250 (≈5 por pregunta)

---

### 3.8 `RedFlags` — Señales de alerta en respuestas conductuales

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `BehavioralQuestionId` | `INT` | NO | — | FK → `BehavioralQuestions.Id` (CASCADE DELETE) |
| 3 | `FlagText` | `NVARCHAR(500)` | NO | — | Descripción de la señal de alerta |

**Filas:** 200 (≈4 por pregunta)

---

### 3.9 `ExampleAnswers` — Respuestas ejemplo para calibrar el evaluador

| # | Columna | Tipo | NULL | Default | Descripción |
|---|---------|------|------|---------|-------------|
| 1 | `Id` | `INT IDENTITY` | NO | — | PK |
| 2 | `BehavioralQuestionId` | `INT` | NO | — | FK → `BehavioralQuestions.Id` (CASCADE DELETE) |
| 3 | `AnswerText` | `NVARCHAR(MAX)` | NO | — | Texto de respuesta de calidad |
| 4 | `Score` | `INT` | NO | — | Score esperado de la respuesta (1–10) |

**Filas:** 50 (1 por pregunta)

---

## 4. Catálogo de enumeraciones

Varias columnas en `InterviewSimulator` almacenan enums como `INT`. Tabla de equivalencias:

### 4.1 `QuestionCategory` (en `ScrapedQuestions.Category`)

| Valor | Nombre |
|-------|--------|
| 0 | Technical |
| 1 | Behavioral |
| 2 | Situational |
| 3 | General |
| 99 | Unknown |

### 4.2 `ContentCategory` (en `ScrapedDocuments.Category`)

Catálogo extenso de tecnologías + temas. Algunos representativos:

| Rango | Familia | Ejemplos |
|-------|---------|----------|
| 1–13 | Lenguajes | `Java=1`, `Python=2`, `JavaScript=3`, `TypeScript=4`, `CSharp=5`, `Go=6`, `Rust=7` |
| 20–34 | Frameworks/runtimes | `React=20`, `Angular=21`, `NextJs=23`, `NodeJs=24`, `Django=26`, `SpringBoot=28`, `AspNetCore=29`, `DotNet=30` |
| 40–47 | Bases de datos | `Sql=40`, `MySql=41`, `PostgreSql=42`, `MongoDb=43`, `Redis=44`, `SqlServer=46` |
| 50–60 | DevOps/Cloud | `Docker=50`, `Kubernetes=51`, `Aws=52`, `Azure=53`, `Gcp=54`, `CiCd=55`, `Terraform=56`, `Linux=57`, `Git=58` |
| 70–77 | Calidad de código | `Oop=70`, `Solid=72`, `DesignPatterns=73`, `CleanCode=74`, `Testing=76`, `Tdd=77` |
| 80–87 | Arquitectura | `Microservices=80`, `RestApi=81`, `GraphQL=82`, `SystemDesign=83`, `CleanArchitecture=84`, `Cqrs=86`, `Ddd=87` |
| 90–105 | Estructuras de datos / algoritmos | `Arrays=90`, `Trees=92`, `Graphs=93`, `Sorting=100`, `DynamicProgramming=102` |
| 110–114 | Ciencias de la computación | `OperatingSystems=110`, `ComputerNetworks=111`, `Dbms=112`, `Concurrency=113` |
| 120–129 | Roles | `Backend=120`, `Frontend=121`, `FullStack=122`, `DevOps=123`, `Cloud=125`, `AiMl=127`, `Security=128` |
| 200, 999 | Genéricos | `General=200`, `Unknown=999` |

(El listado completo está en `Scraping_module/src/InterviewSimulator.Scraping.Core/Models/Enums/ContentCategory.cs`.)

### 4.3 `DifficultyLevel` (en `ScrapedQuestions.DifficultyLevel`, `ScrapedDocuments.Difficulty`)

| Valor | Nombre |
|-------|--------|
| 0 | Junior |
| 1 | Mid |
| 2 | Senior |
| 99 | Unknown |

> Equivalente a `SeniorityLevel` que se usa en `ProfileLevels.Level` de `UsersDB`.

### 4.4 `SourceType` (en `ScrapedSources.SourceType`)

| Valor | Nombre |
|-------|--------|
| 0 | BlogPlatform |
| 1 | JobBoard |
| 2 | CodingPlatform |
| 3 | ProfessionalNetwork |
| 4 | Forum |
| 5 | OfficialDocumentation |
| 6 | TechnicalEncyclopedia |
| 7 | EducationalPlatform |
| 8 | GitHubRepository |
| 9 | ArchitectureReference |
| 99 | Other |

### 4.5 `ContentType` (en `ScrapedDocuments.ContentType`)

| Valor | Nombre |
|-------|--------|
| 0 | Documentation |
| 1 | Tutorial |
| 2 | Article |
| 3 | Reference |
| 4 | Guide |
| 5 | Cheatsheet |
| 6 | Pattern |
| 7 | Comparison |
| 8 | InterviewQA |
| 9 | GitHubRepo |
| 99 | Unknown |

### 4.6 `ScrapingStatus` (en `ScrapingJobs.Status`)

| Valor | Nombre |
|-------|--------|
| 0 | Pending |
| 1 | Running |
| 2 | Completed |
| 3 | CompletedWithErrors |
| 4 | Failed |

### 4.7 `ProcessingState` (en `ProcessingStatuses.State`)

| Valor | Nombre | Descripción |
|-------|--------|-------------|
| 0 | Pending | A la espera |
| 1 | Cleaned | HTML limpiado |
| 2 | Chunked | Dividido en chunks |
| 3 | Embedded | Embeddings calculados |
| 4 | Stored | Persistido en Qdrant |
| 5 | Failed | Falló alguna etapa |
| 6 | Skipped | Omitida intencionalmente |

---

## 5. Relaciones (Foreign Keys)

### 5.1 UsersDB

```
Roles ───< Usuarios ───< RefreshTokens (CASCADE)
                 ├──< AuditLogs (SET NULL)
                 └──< InterviewSessions (CASCADE)
                              ├──< InterviewMessages (CASCADE)
                              └──< InterviewSessionTechnologies >── Technologies (CASCADE en ambas)
                              └─── ITProfiles (SET NULL)

ITAreas ───< ITProfiles
                ├──< ProfileLevels (CASCADE)
                ├──< ProfileCertifications (CASCADE)
                └──< ProfileTechnologies >── Technologies (CASCADE en ambas)
```

### 5.2 InterviewSimulator

```
ScrapedSources ───< ScrapedQuestions (NO ACTION)
                       └── self-ref: DuplicateOfId (NO ACTION)
              ───< ScrapedDocuments (NO ACTION)
                       ├── self-ref: ParentDocumentId (NO ACTION)
                       └── self-ref: DuplicateOfId (NO ACTION)
              ───< ScrapingJobs (NO ACTION)

BehavioralQuestions ───< EvaluationCriteria (CASCADE)
                  ───< RedFlags (CASCADE)
                  ───< ExampleAnswers (CASCADE)
```

> **Nota:** `ProcessingStatuses.ScrapedQuestionId` no tiene FK declarada en BD (es una relación lógica gestionada por el RAG worker para evitar contención cross-context).

---

## 6. Qdrant — colección vectorial

No es relacional pero forma parte del esquema de datos. Reside en el contenedor `is_qdrant` montado en `./data/qdrant/`.

**Colección:** `interview_questions`

| Atributo | Valor |
|----------|-------|
| Vectores | 29,371 |
| Dimensiones | 768 |
| Métrica | Coseno |
| Modelo de embedding | `nomic-embed-text` (vía Ollama, OpenAI-compatible) |
| Origen | Chunks generados a partir de `ScrapedQuestions` (1:N) y `ScrapedDocuments` |
| Trazabilidad | `ProcessingStatuses.QdrantPointIds` referencia los IDs de los puntos |

**Payload (metadatos por punto):**

| Campo | Tipo | Origen |
|-------|------|--------|
| `question_id` | int | `ScrapedQuestions.Id` (cuando aplica) |
| `document_id` | int | `ScrapedDocuments.Id` (cuando aplica) |
| `technology` | string | `Technology` de la fila origen |
| `category` | int | Enum `QuestionCategory` o `ContentCategory` |
| `difficulty` | int | Enum `DifficultyLevel` |
| `language` | string | `es` / `en` |
| `chunk_type` | int | Enum `ChunkType` (`QuestionAnswer`/`Explanation`/`CodeExample`/`GeneralContent`) |
| `text` | string | Chunk de texto vectorizado |

El cliente `QdrantSearchClient` (en `Interview_TT/Interview_Base/Services/`) consulta esta colección vía Scroll API con filtros por `technology`/`difficulty`/`category` y over-fetch ×4 + shuffle para variedad.

---

## Apéndice — Cómo regenerar este diccionario

```bash
# Asumiendo el stack arriba
docker exec -i is_sqlserver /opt/mssql-tools18/bin/sqlcmd -C \
  -S localhost -U sa -P "$SA_PASSWORD" -d UsersDB \
  -Q "SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE, CHARACTER_MAXIMUM_LENGTH, IS_NULLABLE, COLUMN_DEFAULT
      FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA='dbo'
      ORDER BY TABLE_NAME, ORDINAL_POSITION;"
```

Repetir con `-d InterviewSimulator`. Para FKs usar `sys.foreign_keys` joined con `sys.foreign_key_columns`. Para conteos, `sys.partitions` con `index_id IN (0,1)`.
