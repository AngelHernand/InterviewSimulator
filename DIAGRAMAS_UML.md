# DIAGRAMAS UML — InterviewSimulator

> **Propósito:** este documento contiene los diagramas de **secuencia** y **actividad** de todo el sistema en notación **PlantUML**, listos para copiar / renderizar / redibujar en la herramienta de su preferencia (PlantUML server, VS Code PlantUML extension, draw.io, Visio, Lucidchart).
>
> **Cómo renderizar rápido:**
> - Online: pegar el bloque entre `@startuml` y `@enduml` en https://www.plantuml.com/plantuml/
> - VS Code: extensión `jebbs.plantuml` + `Alt+D`
> - CLI local: `java -jar plantuml.jar archivo.puml`

---

## Índice

1. [Convenciones](#1-convenciones)
2. [Diagramas de Secuencia](#2-diagramas-de-secuencia)
   - **Auth:** SEQ-01 Registro · SEQ-02 Login · SEQ-03 Refresh · SEQ-04 Logout · SEQ-05 Cambio de contraseña
   - **Usuarios:** SEQ-06 Listar/Consultar · SEQ-07 Crear · SEQ-08 Actualizar/Bloquear/Eliminar
   - **Catálogo de Perfiles:** SEQ-09 Wizard
   - **Entrevista:** SEQ-10 Configurar · SEQ-11 Enviar mensaje · SEQ-12 Finalizar · SEQ-13 Obtener/Listar · SEQ-14 Tecnologías scraping-status
   - **Auditoría:** SEQ-15 Consulta
   - **Health:** SEQ-16 Health check
   - **Pipelines offline:** SEQ-17 Scraping · SEQ-18 RAG
   - **Mensajería:** SEQ-19 Publicación MassTransit
3. [Diagramas de Actividad](#3-diagramas-de-actividad)
   - ACT-01 Ciclo de vida de la entrevista (E2E)
   - ACT-02 Login con bloqueo por intentos
   - ACT-03 Auto-refresh JWT
   - ACT-04 Schedule de turnos forzados T1-T12
   - ACT-05 Retry escalonado del LLM
   - ACT-06 Detección de cierre de entrevista
   - ACT-07 Evaluación final con JSON retry
   - ACT-08 Pipeline de Scraping
   - ACT-09 Procesamiento RAG (state machine)
   - ACT-10 Reconciliación del catálogo

---

## 1. Convenciones

### Actores estándar (úsenlos consistentes en todo el documento)

| Sigla | Rol | Notación PlantUML |
|---|---|---|
| **U** | Usuario (browser) | `actor U as "Usuario"` |
| **FE** | Frontend React 19 (`users-web`, Nginx :3000) | `participant FE as "Frontend\nReact 19"` |
| **GW** | API Gateway YARP (:5000, alias `backend`) | `participant GW as "Gateway\nYARP"` |
| **API** | Interview API .NET 8 (:8080) | `participant API as "Interview API"` |
| **DB** | SQL Server 2022 (UsersDB) | `database DB as "SQL Server\nUsersDB"` |
| **DBS** | SQL Server (InterviewSimulator) | `database DBS as "SQL Server\nInterviewSimulator"` |
| **VDB** | Qdrant (colección `interview_questions`) | `database VDB as "Qdrant"` |
| **LLM** | Ollama (`qwen2.5:7b`, `nomic-embed-text`) | `participant LLM as "Ollama"` |
| **MQ** | RabbitMQ vía MassTransit | `queue MQ as "RabbitMQ"` |
| **SW** | Scraping Worker (perfil `pipeline`) | `participant SW as "Scraping Worker"` |
| **RW** | RAG Worker (perfil `pipeline`) | `participant RW as "RAG Worker"` |
| **WEB** | Sitios externos scrapeados | `boundary WEB as "Sitios externos"` |
| **OP** | Operador / DevOps (línea de comandos) | `actor OP as "Operador"` |

### Estilo PlantUML recomendado (incluir al inicio de cada diagrama)

```plantuml
skinparam backgroundColor white
skinparam shadowing false
skinparam sequence {
  ArrowColor #2C3E50
  LifeLineBorderColor #2C3E50
  ParticipantBorderColor #2C3E50
  ParticipantBackgroundColor #ECF0F1
  ActorBackgroundColor #ECF0F1
}
skinparam activity {
  BorderColor #2C3E50
  BackgroundColor #ECF0F1
  DiamondBorderColor #2C3E50
}
```

---

# 2. Diagramas de Secuencia

---

## SEQ-01 · Registro de usuario

**Endpoint:** `POST /api/auth/register`
**Caso de uso:** Un visitante se registra como usuario nuevo. La cuenta queda activa y autenticada inmediatamente (auto-login).
**Referencia código:** `Interview_TT/Interview_Base/Controllers/AuthController.cs`, `Services/AuthService.cs`, `Validators/RegisterRequestValidator.cs`

```plantuml
@startuml SEQ-01-Registro
skinparam backgroundColor white
skinparam shadowing false
title SEQ-01 · Registro de usuario

actor U as "Usuario"
participant FE as "Frontend\nReact 19"
participant GW as "Gateway\nYARP"
participant API as "Interview API"
database DB as "SQL Server\nUsersDB"

U -> FE: Llena formulario (Nombre, Email, Password)
FE -> FE: Validación cliente
FE -> GW: POST /api/auth/register\n{nombre, email, password}
GW -> GW: Rate limit global (100/min)
GW -> API: Reenvío
API -> API: FluentValidation\n(RegisterRequestValidator)

API -> DB: SELECT 1 FROM Usuarios\nWHERE Email=@e
DB --> API: existe? sí/no

alt Email ya registrado
    API --> FE: 409 Conflict\n{success:false, message:"Email en uso"}
else Email disponible
    API -> API: BCrypt.HashPassword\n(workFactor=11)
    API -> DB: SELECT Id FROM Roles\nWHERE Nombre='User'
    DB --> API: RolId
    API -> DB: INSERT INTO Usuarios\n(Nombre, Email, PasswordHash, RolId, Activo=1)
    DB --> API: UsuarioId
    API -> API: Generar JWT (exp=60min)\n+ RefreshToken (exp=7d)
    API -> DB: INSERT INTO RefreshTokens
    API -> DB: INSERT INTO AuditLogs\n(Accion='Register')
    API --> FE: 201 Created\n{token, refreshToken, user}
    FE -> FE: localStorage.setItem(...)
    FE -> U: Redirige a /interview
end

@enduml
```

**Notas:**
- `BCrypt.WorkFactor = 11` (configurable en `appsettings.json`).
- Todos los endpoints retornan `ApiResponseDto<T>` = `{success, message, data, errors}`.
- El registro escribe siempre una entrada en `AuditLogs` mediante el `AuditMiddleware`.

---

## SEQ-02 · Login con bloqueo por intentos fallidos

**Endpoint:** `POST /api/auth/login`
**Caso de uso:** Autenticación con email + password. Implementa lockout tras 5 intentos fallidos en 30 minutos.
**Referencia código:** `Services/AuthService.cs`, `Models/LoginAttempt.cs`, `Models/Usuario.cs` (campo `BloqueadoHasta`)

```plantuml
@startuml SEQ-02-Login
skinparam backgroundColor white
skinparam shadowing false
title SEQ-02 · Login con bloqueo por intentos

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server\nUsersDB"

U -> FE: email + password
FE -> GW: POST /api/auth/login
GW -> GW: Rate limit "auth-login"\n(20/min, estricto)
GW -> API: Reenvío
API -> DB: SELECT * FROM Usuarios\nWHERE Email=@e AND Activo=1
DB --> API: Usuario?

alt Usuario no existe / inactivo
    API -> DB: INSERT LoginAttempts\n(Email, IP, Exito=0)
    API --> FE: 401 Unauthorized
else Usuario existe
    alt BloqueadoHasta > now
        API --> FE: 423 Locked\n"Cuenta bloqueada hasta @t"
    else No bloqueado
        API -> API: BCrypt.Verify(password, hash)
        alt Verify ok
            API -> DB: INSERT LoginAttempts\n(Exito=1)
            API -> API: Generar JWT + RefreshToken
            API -> DB: INSERT RefreshTokens
            API -> DB: INSERT AuditLogs (Accion='Login')
            API --> FE: 200 OK\n{token, refreshToken, user}
            FE -> FE: Guardar en localStorage
            FE -> U: Redirige según rol\n(Admin -> /dashboard)\n(User -> /interview)
        else Verify falla
            API -> DB: INSERT LoginAttempts\n(Exito=0)
            API -> DB: SELECT COUNT(*) FROM LoginAttempts\nWHERE Email=@e AND Exito=0\nAND Fecha > DATEADD(MINUTE,-30,now)
            DB --> API: count
            alt count >= 5
                API -> DB: UPDATE Usuarios\nSET BloqueadoHasta=DATEADD(MINUTE,30,now)
                API --> FE: 423 Locked
            else
                API --> FE: 401 Unauthorized\n(intentos restantes: 5-count)
            end
        end
    end
end

@enduml
```

**Notas:**
- `ClockSkew = 0` en la API; `30 s` en el gateway (tolerancia para drift).
- El header `X-Real-IP` lo añade Nginx; el gateway lo propaga.

---

## SEQ-03 · Refresh automático del token (interceptor 401)

**Endpoint:** `POST /api/auth/refresh`
**Caso de uso:** Cualquier petición protegida que recibe 401 dispara el interceptor de Axios, intenta renovar el JWT con el refresh token, y reintenta la petición original. Es transparente para el usuario.
**Referencia código:** `Interview_TT/users-web/src/services/api.js:24-72`, `Services/AuthService.RefreshTokenAsync`

```plantuml
@startuml SEQ-03-RefreshToken
skinparam backgroundColor white
skinparam shadowing false
title SEQ-03 · Refresh automático del token

participant FE as "Frontend\n(Axios interceptor)"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

FE -> GW: GET /api/<recurso>\nAuthorization: Bearer <expirado>
GW -> API: Reenvío
API --> FE: 401 Unauthorized
FE -> FE: Interceptor captura 401\n(api.js:24-72)

alt No hay refreshToken en localStorage
    FE -> FE: Limpia localStorage
    FE -> FE: Redirige a /login
else Hay refreshToken
    FE -> GW: POST /api/auth/refresh\n{token, refreshToken}\n(timeout 120s)
    GW -> API: Reenvío
    API -> DB: SELECT * FROM RefreshTokens\nWHERE Token=@rt\nAND Revocado=0\nAND Expira>now
    DB --> API: Token?
    alt Token inválido / expirado
        API --> FE: 401 Unauthorized
        FE -> FE: Limpia localStorage
        FE -> FE: Redirige a /login
    else Token válido
        API -> DB: UPDATE RefreshTokens\nSET Revocado=1\nWHERE Id=@old
        API -> API: Genera JWT + RefreshToken nuevos
        API -> DB: INSERT RefreshTokens (rotación)
        API --> FE: 200 OK\n{token, refreshToken}
        FE -> FE: Actualiza localStorage
        FE -> GW: Reintenta request original\nAuthorization: Bearer <nuevo>
        GW -> API: Reenvío
        API --> FE: 200 OK
    end
end

@enduml
```

**Notas:**
- **Rotación de refresh:** cada refresh emite uno nuevo y revoca el anterior — mitiga replay attacks.
- El timeout de 120 s en el frontend es por la posible cold-start del backend, no del refresh en sí.

---

## SEQ-04 · Logout

**Endpoint:** `POST /api/auth/logout` `[Authorize]`
**Caso de uso:** Cierre de sesión. El refresh token se revoca server-side; el JWT se descarta client-side (es stateless).

```plantuml
@startuml SEQ-04-Logout
skinparam backgroundColor white
skinparam shadowing false
title SEQ-04 · Logout

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

U -> FE: Click "Cerrar sesión"
FE -> GW: POST /api/auth/logout\nAuthorization: Bearer <jwt>\nBody: {refreshToken}
GW -> GW: Valida JWT
GW -> API: Reenvío
API -> DB: UPDATE RefreshTokens\nSET Revocado=1\nWHERE Token=@rt
API -> DB: INSERT AuditLogs\n(Accion='Logout')
API --> FE: 200 OK
FE -> FE: localStorage.clear()\n(token, refreshToken, user)
FE -> U: Redirige a /login

@enduml
```

**Nota:** el bloque `try/finally` en `authService.logout()` garantiza la limpieza local aunque el endpoint falle (offline-first).

---

## SEQ-05 · Cambio de contraseña

**Endpoint:** `POST /api/auth/change-password` `[Authorize]`
**Caso de uso:** Usuario autenticado cambia su contraseña. Requiere la contraseña actual.

```plantuml
@startuml SEQ-05-CambioPassword
skinparam backgroundColor white
skinparam shadowing false
title SEQ-05 · Cambio de contraseña

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

U -> FE: passwordActual, passwordNueva,\nconfirmarPassword
FE -> FE: Validación cliente\n(passwords coinciden, fortaleza)
FE -> GW: POST /api/auth/change-password
GW -> API: Reenvío
API -> API: FluentValidation\n(ChangePasswordValidator)
API -> DB: SELECT PasswordHash FROM Usuarios\nWHERE Id=@userId
DB --> API: hash actual
API -> API: BCrypt.Verify(passwordActual, hash)
alt Verify falla
    API --> FE: 400 Bad Request\n"Contraseña actual incorrecta"
else Verify ok
    API -> API: BCrypt.HashPassword(passwordNueva)
    API -> DB: UPDATE Usuarios\nSET PasswordHash=@new,\nFechaModificacion=now
    API -> DB: UPDATE RefreshTokens\nSET Revocado=1\nWHERE UsuarioId=@userId
    note right of API: Invalida todos los refresh tokens\npor seguridad
    API -> DB: INSERT AuditLogs (Accion='ChangePassword')
    API --> FE: 200 OK
    FE -> U: Toast "Contraseña actualizada.\nVuelve a iniciar sesión"
    FE -> FE: localStorage.clear()
    FE -> U: Redirige a /login
end

@enduml
```

---

## SEQ-06 · Listar y consultar usuarios

**Endpoints:** `GET /api/users/me`, `GET /api/users` (paginado), `GET /api/users/{id}` `[Authorize]` (admin para listado completo)
**Caso de uso:** Consultar perfil propio o listar/consultar usuarios (solo admin).

```plantuml
@startuml SEQ-06-ListarUsuarios
skinparam backgroundColor white
skinparam shadowing false
title SEQ-06 · Listar y consultar usuarios

actor A as "Admin / Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

== GET /api/users/me ==
A -> FE: Abre /profile
FE -> GW: GET /api/users/me\nAuthorization: Bearer <jwt>
GW -> API: Reenvío (valida JWT)
API -> DB: SELECT u.*, r.Nombre AS Rol\nFROM Usuarios u\nJOIN Roles r ON u.RolId=r.Id\nWHERE u.Id=@userId
DB --> API: Usuario
API --> FE: 200 OK\n{ id, nombre, email, rol, fechaCreacion }

== GET /api/users (paginado, solo Admin) ==
A -> FE: Abre /users
FE -> GW: GET /api/users?page=1&pageSize=10
GW -> API: Reenvío
API -> API: Verifica rol = 'Admin'
alt No es admin
    API --> FE: 403 Forbidden
else Es admin
    API -> DB: SELECT * FROM vw_UsuariosActivos\nORDER BY FechaCreacion DESC\nOFFSET @off ROWS FETCH NEXT @ps
    API -> DB: SELECT COUNT(*) FROM Usuarios
    API --> FE: 200 OK\n{ items[], total, page, pageSize }
end

== GET /api/users/{id} ==
FE -> GW: GET /api/users/{id}
GW -> API: Reenvío
API -> DB: SELECT FROM Usuarios JOIN Roles\nWHERE Id=@id
DB --> API: Usuario
API --> FE: 200 OK | 404 Not Found

@enduml
```

---

## SEQ-07 · Crear usuario (admin)

**Endpoint:** `POST /api/users` `[Authorize(Roles="Admin")]`

```plantuml
@startuml SEQ-07-CrearUsuario
skinparam backgroundColor white
skinparam shadowing false
title SEQ-07 · Crear usuario (admin)

actor A as "Admin"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

A -> FE: Formulario "Nuevo usuario"\n(nombre, email, password, rol)
FE -> GW: POST /api/users
GW -> API: Reenvío (valida JWT y rol Admin)
API -> API: FluentValidation\n(UserCreateValidator)
API -> DB: SELECT 1 FROM Usuarios WHERE Email=@e
DB --> API: existe?
alt Email duplicado
    API --> FE: 409 Conflict
else
    API -> API: BCrypt.HashPassword
    API -> DB: SELECT Id FROM Roles WHERE Nombre=@rol
    API -> DB: INSERT INTO Usuarios\n(Nombre, Email, PasswordHash, RolId, Activo=1)
    API -> DB: INSERT AuditLogs\n(Accion='UserCreate', UsuarioAfectadoId=@new)
    API --> FE: 201 Created\n{ id, nombre, email, rol }
    FE -> A: Toast + navega a lista
end

@enduml
```

---

## SEQ-08 · Actualizar / Bloquear / Eliminar usuario

**Endpoints:** `PUT /api/users/{id}`, `PUT /api/users/{id}/block`, `DELETE /api/users/{id}` (todos `Admin`)

```plantuml
@startuml SEQ-08-ModificarUsuario
skinparam backgroundColor white
skinparam shadowing false
title SEQ-08 · Actualizar / Bloquear / Eliminar usuario

actor A as "Admin"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

== PUT /api/users/{id} (actualizar) ==
A -> FE: Edita formulario y guarda
FE -> GW: PUT /api/users/{id}\n{nombre, email, rol}
GW -> API: Reenvío
API -> DB: UPDATE Usuarios SET ...\nFechaModificacion=now\nWHERE Id=@id
API -> DB: INSERT AuditLogs (Accion='UserUpdate')
API --> FE: 200 OK

== PUT /api/users/{id}/block (bloquear / desbloquear) ==
A -> FE: Toggle "Bloquear"
FE -> GW: PUT /api/users/{id}/block\n{activo: false}
GW -> API: Reenvío
API -> DB: UPDATE Usuarios\nSET Activo=@a\nWHERE Id=@id
note right of API: Si Activo=false:\nrevocar refresh tokens
API -> DB: UPDATE RefreshTokens\nSET Revocado=1\nWHERE UsuarioId=@id
API -> DB: INSERT AuditLogs (Accion='UserBlock')
API --> FE: 200 OK

== DELETE /api/users/{id} ==
A -> FE: Confirma eliminación
FE -> GW: DELETE /api/users/{id}
GW -> API: Reenvío
API -> DB: SELECT 1 FROM InterviewSessions\nWHERE UsuarioId=@id
DB --> API: tiene sesiones?
alt Tiene sesiones
    note right of API: Cascade configurado en EF\nelimina sesiones + mensajes
end
API -> DB: DELETE FROM Usuarios WHERE Id=@id
API -> DB: INSERT AuditLogs (Accion='UserDelete')
API --> FE: 204 No Content

@enduml
```

**Nota:** la eliminación tiene **cascade** sobre `InterviewSessions` y `RefreshTokens`, **set null** sobre `AuditLogs.UsuarioId` (preserva el log).

---

## SEQ-09 · Wizard de configuración (catálogo de perfiles)

**Endpoints:** `GET /api/profiles/areas`, `GET /api/profiles?areaId={id}`, `GET /api/profiles/{id}/stack?level={lvl}`
**Caso de uso:** El frontend recorre el catálogo de perfiles IT en 4 pasos antes de configurar la entrevista.
**Referencia código:** `Controllers/ProfilesController.cs`, `Services/ProfileService.cs`, `Services/Seeding/ITProfileSeederHostedService.cs`

```plantuml
@startuml SEQ-09-WizardSetup
skinparam backgroundColor white
skinparam shadowing false
title SEQ-09 · Wizard de configuración (4 pasos)

actor U as "Usuario"
participant FE as "Frontend\n(InterviewSetup.jsx)"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

U -> FE: Abre /interview/setup

== Paso 1: Áreas ==
FE -> GW: GET /api/profiles/areas
GW -> API: Reenvío
API -> DB: SELECT * FROM ITAreas\nORDER BY Orden
DB --> API: 9 áreas
API --> FE: [{id, nombre, descripcion, icono}]
FE -> U: Muestra grid de 9 áreas

== Paso 2: Perfiles del área ==
U -> FE: Selecciona área
FE -> GW: GET /api/profiles?areaId={id}
GW -> API: Reenvío
API -> DB: SELECT * FROM ITProfiles\nWHERE AreaId=@id
DB --> API: ~3 perfiles
API --> FE: [{id, nombre, descripcion, niveles[]}]
FE -> U: Muestra perfiles disponibles

== Paso 3: Nivel ==
U -> FE: Selecciona Junior / Mid / Senior
note right of FE: No requiere call al backend\n(los niveles vienen en step 2)

== Paso 4: Stack ==
U -> FE: Avanza a stack
FE -> GW: GET /api/profiles/{id}/stack?level={lvl}
GW -> API: Reenvío
API -> DB: SELECT t.*, pt.IsCore\nFROM Technologies t\nJOIN ProfileTechnologies pt\nON t.Id=pt.TechnologyId\nWHERE pt.ProfileId=@id\nAND pt.Level=@lvl
DB --> API: techs (core + complementarias)
API --> FE: [{id, nombre, isCore, isScraped}]
FE -> U: Checkboxes; pre-marca isCore=true

U -> FE: Confirma selección
note over FE: Pasa a SEQ-10 (configurar entrevista)

@enduml
```

**Nota:** el seeder `ITProfileSeederHostedService` se ejecuta una vez al arranque y rellena el catálogo (9 áreas, 25 perfiles, ~120 tecnologías) si está vacío.

---

## SEQ-10 · Configurar entrevista (★ flujo central)

**Endpoint:** `POST /api/interviews/configure` `[Authorize]`
**Caso de uso:** Núcleo del sistema. Construye el contexto RAG, lo re-rankea con LLM, mezcla preguntas conductuales, persiste sesión y genera el primer turno del entrevistador.
**Referencia código:** `Services/InterviewService.cs:ConfigureInterviewAsync`, `LlmReranker.cs`, `QdrantSearchClient.cs`, `BehavioralQuestionProvider.cs`, `OllamaClient.cs`

```plantuml
@startuml SEQ-10-ConfigurarEntrevista
skinparam backgroundColor white
skinparam shadowing false
title SEQ-10 · Configurar entrevista (POST /configure)

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server\nUsersDB"
database DBS as "SQL Server\nInterviewSimulator"
database VDB as "Qdrant"
participant LLM as "Ollama\nqwen2.5:7b"
queue MQ as "RabbitMQ"

U -> FE: Confirma stack en wizard
FE -> GW: POST /api/interviews/configure\n{profileId, level,\nselectedTechnologyIds[]}\n(timeout 120s)
GW -> API: Reenvío (valida JWT)
API -> API: FluentValidation\n(ConfigureInterviewRequestValidator)

API -> DB: SELECT ITProfile + ProfileTechnology\nWHERE ProfileId=@id
DB --> API: perfil + techs válidas
API -> API: Valida selectedTechs ⊆ profileTechs

== RAG: recuperar contexto técnico ==
API -> VDB: Scroll points\nfilter: category=Technical,\ndifficulty=@lvl,\ntechnologies should-OR @selected\nlimit = topK × PoolMultiplier (4)
VDB --> API: ~40 candidatos
API -> API: Shuffle (variedad entre sesiones)

== LLM Reranker (opcional, default=on) ==
alt Reranking:Enabled
    API -> LLM: POST /api/chat\n[system: "Ordena los siguientes\nchunks por relevancia"]\n[user: lista 1..40]\nT=0.0, JSON
    LLM --> API: [3,17,22,1,...]\n(orden 1-based, JSON)
    alt JSON inválido / error
        API -> API: Fallback: orden Qdrant
    end
    API -> API: Top 10 reranked
end

== Behavioral block ==
API -> DBS: SELECT TOP 5 * FROM BehavioralQuestions\nORDER BY NEWID()\n(estratificado: 1 por categoría)
DBS --> API: 5 preguntas conductuales

== System prompt ==
API -> API: BuildSystemPromptForProfile()\n· perfil + nivel + stack\n· 10 técnicas (Qdrant + reranker)\n· 5 conductuales\n· instrucción cross-tech si ≥2 techs\n· schedule de turnos T1-T12
note right of API: Tamaño ~7-8K tokens\nrequiere num_ctx=16384

== Persistencia ==
API -> DB: BEGIN TRANSACTION\n(ExecutionStrategy)
API -> DB: INSERT InterviewSession\n(UsuarioId, ProfileId, Level,\nEstado='EnCurso', SystemPrompt)
API -> DB: INSERT InterviewSessionTechnology[]\n(SessionId, TechnologyId)
API -> DB: INSERT InterviewMessage\n(orden=0, rol='system')
API -> DB: COMMIT

== Kickoff (primer turno) ==
API -> LLM: POST /api/chat\n[system: full prompt]\n[user: kickoff sintético]\nT=0.7, num_ctx=16384
note right of LLM: Cold start primera vez ~60s
LLM --> API: "Hola, soy tu entrevistador..."\n+ primera pregunta
API -> DB: INSERT InterviewMessage\n(orden=1, rol='assistant')

== Evento ==
API -> MQ: Publish<EntrevistaIniciada>\n{SessionId, UserId, Tipo,\nTecnologia, Nivel, Timestamp}
note right of MQ: Si MQ caído:\nNullPublishEndpoint\n(no rompe el flujo)

API --> FE: 201 Created\n{sessionId, primerMensaje}
FE -> U: Navega a /interview/{sessionId}

@enduml
```

**Notas críticas:**
- El kickoff `user` message es **sintético**, no se persiste (evita que Llama 3.1 colapse a "asistente genérico").
- `CreateExecutionStrategy` es obligatorio porque `EnableRetryOnFailure` bloquea transacciones iniciadas por usuario.
- Tiempo total típico: 5-15 s (sin cold start), 60-90 s con cold start.

---

## SEQ-11 · Enviar mensaje (con forced-turn + retry escalonado)

**Endpoint:** `POST /api/interviews/{sessionId}/messages` `[Authorize]`
**Caso de uso:** Cada turno del candidato. La API inyecta una instrucción forzada según el bloque (T2-T6 conductual, T7-T11 técnico, T12 cierre), llama a Ollama con retry de 3 niveles, y detecta cierre.
**Referencia código:** `Services/InterviewService.cs:SendMessageAsync`

```plantuml
@startuml SEQ-11-EnviarMensaje
skinparam backgroundColor white
skinparam shadowing false
title SEQ-11 · Enviar mensaje (con forced-turn + retry)

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"
participant LLM as "Ollama"
queue MQ as "RabbitMQ"

U -> FE: Escribe respuesta
FE -> GW: POST /api/interviews/{id}/messages\n{contenido}\n(timeout 120s)
GW -> API: Reenvío

API -> DB: SELECT InterviewSession\nWHERE Id=@s AND UsuarioId=@u
DB --> API: Sesión
alt No autorizado / no existe
    API --> FE: 404 Not Found
end
alt Estado != 'EnCurso'
    API --> FE: 409 Conflict\n"Sesión finalizada"
end

API -> DB: SELECT COUNT(*) FROM InterviewMessages\nWHERE SessionId=@s
alt count >= 50
    API --> FE: 409 "Límite de mensajes"
end

API -> DB: INSERT InterviewMessage\n(rol='user', orden=N, contenido)

== Forced turn schedule ==
API -> API: turno = COUNT(rol='assistant') + 1
API -> API: forcedInstruction =\n  · T1: opener libre\n  · T2-T6: pregunta conductual #N\n  · T7-T11: nuevo tema técnico\n  · T12+: cierre con [FIN_ENTREVISTA]
API -> API: Anexar forced al FINAL\ndel system prompt
note right of API: NO como mensaje system trailing\n(causaba EOS inmediato en Llama)

== Retry escalonado (3 intentos) ==
group Intento 1: full input
    API -> LLM: POST /api/chat\n[system+forced, ...history, lastUser]\nT=0.7, num_ctx=16384
    LLM --> API: respuesta
end
alt Respuesta vacía / error
    group Intento 2: sin forced
        API -> LLM: POST /api/chat\n(sin forcedInstruction)
        LLM --> API: respuesta
    end
    alt Sigue vacía
        group Intento 3: history truncado
            API -> LLM: POST /api/chat\n(últimos 6 mensajes)
            LLM --> API: respuesta
        end
    end
end

alt Los 3 intentos fallan
    API -> DB: DELETE InterviewMessage\nWHERE Id=@msgUser
    note right of API: Permite al FE reintentar\nsin duplicar
    API --> FE: 502 Bad Gateway
end

== Detección de cierre ==
API -> API: ¿regex tolerante de\n[FIN_ENTREVISTA]\n(asteriscos, paréntesis, comillas)?
API -> API: ¿LooksLikeFarewell()?\n(≥2 señales de despedida\n+ ausencia de "?")
alt Cierre detectado
    API -> DB: UPDATE InterviewSession\nSET Estado='Finalizada'
end

API -> DB: INSERT InterviewMessage\n(rol='assistant', orden=N+1)
API -> MQ: Publish<RespuestaRecibida>
API --> FE: 200 OK\n{mensaje, entrevistaFinalizada: bool}

alt entrevistaFinalizada=true
    FE -> FE: Auto-redirige a\n/interview/{id}/results
end

@enduml
```

**Notas:**
- El forced-turn se anexa al **final del system prompt** (no como system trailing) — verificado en logs que la otra forma rompía el modelo.
- `num_ctx=16384` es **obligatorio**: el system prompt mide ~7-8K tokens y el default 2048 trunca silenciosamente.

---

## SEQ-12 · Finalizar entrevista (evaluación con LLM)

**Endpoint:** `POST /api/interviews/{sessionId}/end` `[Authorize]`
**Caso de uso:** Cierra la sesión y genera la evaluación final (puntuación, fortalezas, áreas de mejora) en JSON estricto. Idempotente sobre sesiones ya finalizadas.
**Referencia código:** `Services/InterviewService.cs:EndInterviewAsync`

```plantuml
@startuml SEQ-12-FinalizarEntrevista
skinparam backgroundColor white
skinparam shadowing false
title SEQ-12 · Finalizar entrevista (evaluación)

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"
participant LLM as "Ollama"
queue MQ as "RabbitMQ"

U -> FE: Botón "Finalizar"\n(o auto si entrevistaFinalizada)
FE -> GW: POST /api/interviews/{id}/end\n(timeout 300s)
note right of GW: Cluster ActivityTimeout = 5min\n(evita 504 en evaluación larga)
GW -> API: Reenvío

API -> DB: SELECT InterviewSession\nWHERE Id=@s AND UsuarioId=@u
DB --> API: Sesión

alt Estado='Finalizada' && EvaluacionJson != null
    note right of API: Idempotente
    API --> FE: 200 OK (evaluación existente)
else
    API -> DB: SELECT * FROM InterviewMessages\nWHERE SessionId=@s\nORDER BY Orden
    DB --> API: Historial completo

    API -> API: BuildEvaluationPrompt()\n· criterios técnicos\n· criterios conductuales\n· solicita JSON estricto
    
    group Retry JSON (3 intentos)
        API -> LLM: POST /api/chat\nT=0.3 (precisión sobre creatividad)
        LLM --> API: respuesta
        API -> API: TryParse JSON
        alt JSON inválido
            API -> LLM: Reintento con\n"responde solo JSON válido"
            LLM --> API: respuesta
            alt Sigue inválido
                API -> LLM: Tercer intento
                LLM --> API: respuesta
                alt Aún inválido
                    API -> API: Fallback {puntuacion: 0,\nresumen: "Error", ...}
                end
            end
        end
    end

    API -> DB: UPDATE InterviewSession\nSET Estado='Finalizada',\nEvaluacionJson=@j,\nFechaFin=now,\nDuracionSegundos=@d
    
    API -> MQ: Publish<SesionFinalizada>\n{SessionId, UserId,\nEvaluacionJson, Duracion,\nTotalMensajes, Timestamp}

    API --> FE: 200 OK\n{evaluacion: {...}}
end

FE -> U: Renderiza\npuntuacionGeneral,\nfortalezas[], areasDeMejora[]

@enduml
```

**Notas:**
- La evaluación tarda **1-3 minutos** en GPU pequeña por el tamaño del prompt (toda la conversación).
- Por eso `300 s` en el `timeout` del FE, `5 min` en el `ActivityTimeout` del cluster YARP, y `120 s` en el `HttpClient` del `OllamaClient`.

---

## SEQ-13 · Obtener / Listar sesiones

**Endpoints:** `GET /api/interviews/{sessionId}`, `GET /api/interviews?page=1&pageSize=10` `[Authorize]`
**Caso de uso:** El historial del usuario.

```plantuml
@startuml SEQ-13-ObtenerListarSesiones
skinparam backgroundColor white
skinparam shadowing false
title SEQ-13 · Obtener / Listar sesiones

actor U as "Usuario"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

== GET /api/interviews?page=1&pageSize=10 ==
U -> FE: Abre /interview (historial)
FE -> GW: GET /api/interviews?page=1&pageSize=10
GW -> API: Reenvío
API -> DB: SELECT * FROM InterviewSessions\nWHERE UsuarioId=@u\nORDER BY FechaCreacion DESC\nOFFSET @off ROWS FETCH NEXT @ps
API -> DB: SELECT COUNT(*)\nWHERE UsuarioId=@u
API --> FE: { items: [{id, profile, level, estado,\nfechaCreacion, fechaFin, duracion}], total }
FE -> U: Lista con badges (EnCurso, Finalizada,\nCancelada)

== GET /api/interviews/{sessionId} ==
U -> FE: Click en sesión
FE -> GW: GET /api/interviews/{id}
GW -> API: Reenvío
API -> DB: SELECT InterviewSession\nWHERE Id=@s AND UsuarioId=@u
DB --> API: Sesión
API -> DB: SELECT * FROM InterviewMessages\nWHERE SessionId=@s\nORDER BY Orden
DB --> API: Mensajes
API -> DB: SELECT t.* FROM Technologies t\nJOIN InterviewSessionTechnologies ist\nON t.Id=ist.TechnologyId\nWHERE ist.SessionId=@s
API --> FE: { sesion, mensajes[], tecnologias[] }
FE -> U: Renderiza chat o resultados\nsegún Estado

@enduml
```

---

## SEQ-14 · Listar tecnologías y status de scraping (admin)

**Endpoints:** `GET /api/interviews/technologies`, `GET /api/technologies/scraping-status` `[Authorize(Roles="Admin")]`
**Caso de uso:** El admin verifica qué tecnologías tienen contenido scrapeado para sugerir o limitar selecciones.

```plantuml
@startuml SEQ-14-Tecnologias
skinparam backgroundColor white
skinparam shadowing false
title SEQ-14 · Tecnologías y status de scraping

actor A as "Admin"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server\nUsersDB"
database DBS as "SQL Server\nInterviewSimulator"

== GET /api/interviews/technologies ==
FE -> GW: GET /api/interviews/technologies
GW -> API: Reenvío
API -> DB: SELECT * FROM Technologies\nORDER BY Nombre
API --> FE: Lista plana

== GET /api/technologies/scraping-status (Admin) ==
A -> FE: Abre /admin/scraping
FE -> GW: GET /api/technologies/scraping-status
GW -> API: Reenvío (valida rol Admin)
alt No es admin
    API --> FE: 403 Forbidden
else
    API -> DB: SELECT t.*, t.IsScraped, t.LastScrapedAt\nFROM Technologies t
    note right of API: Cross-DB: cuenta documentos en\nInterviewSimulator.ScrapedQuestions
    API -> DBS: SELECT Tecnologia, COUNT(*)\nFROM ScrapedQuestions\nGROUP BY Tecnologia
    API -> API: Join lógico en memoria
    API --> FE: [{id, nombre, isScraped,\nlastScrapedAt, documentCount}]
    FE -> A: Tabla con badges
end

@enduml
```

---

## SEQ-15 · Consulta de auditoría

**Endpoints:** `GET /api/audit/logs`, `GET /api/audit/login-attempts` `[Authorize(Roles="Admin")]`

```plantuml
@startuml SEQ-15-Auditoria
skinparam backgroundColor white
skinparam shadowing false
title SEQ-15 · Consulta de auditoría

actor A as "Admin"
participant FE as "Frontend"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"

== GET /api/audit/logs ==
A -> FE: Abre /admin/audit
FE -> GW: GET /api/audit/logs?\npage=1&pageSize=20\n&from=@d1&to=@d2&accion=Login
GW -> API: Reenvío (valida rol Admin)
API -> DB: SELECT * FROM AuditLogs\nWHERE FechaHora BETWEEN @d1 AND @d2\nAND (Accion=@a OR @a IS NULL)\nORDER BY FechaHora DESC\nOFFSET ... FETCH NEXT
DB --> API: filas
API --> FE: { items, total }

== GET /api/audit/login-attempts ==
FE -> GW: GET /api/audit/login-attempts?\nemail=@e&from=@d1
GW -> API: Reenvío
API -> DB: SELECT * FROM LoginAttempts\nWHERE (Email=@e OR @e IS NULL)\nAND Fecha >= @d1
API --> FE: { items: [{email, ip, exito, fecha}] }

@enduml
```

**Nota:** los `AuditLogs` los escribe automáticamente el `AuditMiddleware` por cada request autenticada con verbo no-GET.

---

## SEQ-16 · Health check del gateway

**Endpoints:** `GET /health`, `/health/ready`, `/health/live` (gateway y API)
**Caso de uso:** Docker healthchecks + monitoreo externo.

```plantuml
@startuml SEQ-16-HealthCheck
skinparam backgroundColor white
skinparam shadowing false
title SEQ-16 · Health check del gateway

actor M as "Docker / Monitor"
participant GW as "Gateway YARP"
participant API as "Interview API"
database DB as "SQL Server"
database VDB as "Qdrant"
participant LLM as "Ollama"
queue MQ as "RabbitMQ"

M -> GW: GET /health
GW ->> API: GET /health
GW ->> DB: SELECT 1
GW ->> VDB: GET /healthz
GW ->> LLM: GET /api/tags
GW ->> MQ: Connection check
note right of GW: Active health check\ncada 30s al cluster interview-api\n(timeout 5s, ConsecutiveFailures)

GW -> GW: Agrega resultados

alt Todos OK
    GW --> M: 200 Healthy\n{checks: [...]}
else Alguno degradado
    GW --> M: 200 Degraded
else Crítico caído
    GW --> M: 503 Unhealthy
end

@enduml
```

---

## SEQ-17 · Pipeline de Scraping (perfil `pipeline`)

**Activación:** `docker compose --profile pipeline up scraping-worker`
**Caso de uso:** Pipeline offline que scrapea 30+ sitios web de preguntas técnicas y las indexa en `InterviewSimulator.ScrapedQuestions`.
**Referencia código:** `Scraping_module/src/InterviewSimulator.Scraping.Worker/`, `ScrapingOrchestrator.cs`, `BaseScraper.cs`, `CatalogReconciler.cs`

```plantuml
@startuml SEQ-17-Scraping
skinparam backgroundColor white
skinparam shadowing false
title SEQ-17 · Pipeline de Scraping

actor OP as "Operador"
participant SW as "Scraping Worker\n(BackgroundService)"
participant ORQ as "ScrapingOrchestrator"
participant SCR as "Scraper concreto\n(BaseScraper)"
boundary WEB as "Sitio externo"
participant CLF as "Classifier"
database DBS as "SQL Server\nInterviewSimulator"
database DB as "SQL Server\nUsersDB"

OP -> SW: docker compose --profile pipeline\nup scraping-worker
SW -> ORQ: RunAllScrapersAsync()
ORQ -> DBS: INSERT ScrapingJobs\n(Estado='InProgress', Inicio=now)

loop Por cada IScraper habilitado en EnabledScrapers
    ORQ -> SCR: ScrapeAsync()
    
    loop Por cada URL en SourceUrls
        SCR -> SCR: Rate limit (1-3s)\n+ User-Agent rotation
        SCR -> WEB: GET <url>
        WEB --> SCR: HTML
        SCR -> SCR: HtmlAgilityPack parse\n+ extract Q&A blocks
        SCR -> SCR: Normalizar (lowercase,\nsin artículos, sin puntuación)
        SCR -> SCR: Detectar idioma\n(LanguageDetector)
        alt idioma ∉ {es, en}
            note right of SCR: Rechaza pt explícitamente
            SCR -> SCR: skip
        end
        SCR -> SCR: Hash SHA-256\n(QuestionFingerprint)
        SCR -> DBS: SELECT 1 FROM ScrapedQuestions\nWHERE Hash=@h
        alt ya existe (dedup hit)
            SCR -> SCR: skip
        else nuevo
            SCR -> CLF: Classify(content)\n→ {categoria, tecnologia,\ndificultad}
            CLF --> SCR: clasificación
            SCR -> DBS: INSERT ScrapedQuestions\n(Pregunta, Respuesta, Hash,\nCategoria, Tecnologia,\nDificultad, Source)
        end
    end
    
    SCR --> ORQ: Stats {procesadas, nuevas, duplicadas}
end

ORQ -> ORQ: Aplicar filtros\nIncludeTechnologies /\nExcludeTechnologies\n(post-clasificación)

ORQ -> DBS: UPDATE ScrapingJobs\nSET Estado='Completed',\nFin=now, Total=@n

== Catalog Reconciliation (cross-DB) ==
ORQ -> DB: UPDATE Technologies\nSET IsScraped=1,\nLastScrapedAt=GETUTCDATE()\nWHERE NombreNormalizado IN\n(SELECT DISTINCT Tecnologia\nFROM ScrapedQuestions)
note right of DB: Requiere\nConnectionStrings__UsersConnection\nya inyectado en docker-compose

SW --> OP: Worker termina\n(restart: "no")

@enduml
```

**Notas:**
- 33 scrapers concretos en `Scrapers/Sites/`.
- El reconciler escribe en **otra base de datos** (`UsersDB.Technologies`) para que el frontend muestre `isScraped` en el wizard.

---

## SEQ-18 · Pipeline RAG (perfil `pipeline`)

**Activación:** `docker compose --profile pipeline up rag-worker`
**Caso de uso:** Procesa preguntas pendientes en `ScrapedQuestions`, las limpia, chunka, embebe (Ollama) y las inserta en Qdrant.
**Referencia código:** `Scraping_module/src/InterviewSimulator.RAG.Worker/`, `RagPipelineWorker.cs`, `Program.cs:110-119`

```plantuml
@startuml SEQ-18-RAG
skinparam backgroundColor white
skinparam shadowing false
title SEQ-18 · Pipeline RAG

actor OP as "Operador"
participant RW as "RAG Worker\n(BackgroundService)"
participant ORQ as "RagPipelineOrchestrator"
participant CLN as "HtmlTextCleaner"
participant CHK as "Chunker\n(InterviewQuestion / Recursive)"
participant ENR as "ChunkMetadataEnricher"
participant EMB as "EmbeddingService"
participant LLM as "Ollama\n(nomic-embed-text)"
participant VS as "QdrantVectorStoreService"
database DBS as "SQL Server\nInterviewSimulator"
database VDB as "Qdrant\ninterview_questions"
queue MQ as "RabbitMQ"

OP -> RW: docker compose --profile pipeline\nup rag-worker
RW -> ORQ: ProcessPendingAsync()

ORQ -> DBS: SELECT TOP @batch * FROM ScrapedQuestions\nWHERE Id NOT IN\n(SELECT ScrapedQuestionId\nFROM ProcessingStatuses\nWHERE Estado='Stored')

loop Por cada pregunta pendiente
    ORQ -> DBS: INSERT ProcessingStatuses\n(ScrapedQuestionId, Estado='Pending')
    
    ORQ -> CLN: Clean(html)
    CLN -> CLN: Remove script/style/nav/footer/iframe\n+ NodesToRemove + ClassesToRemove
    CLN --> ORQ: textoLimpio
    ORQ -> DBS: UPDATE ProcessingStatuses\nSET Estado='Cleaned'
    
    alt tokens < MinTokensForContent
        ORQ -> DBS: UPDATE Estado='Skipped'
        note right: salta a siguiente pregunta
    end
    
    ORQ -> CHK: Split(texto, type)
    alt es Q&A
        CHK -> CHK: InterviewQuestionChunker\n(detección de patrones de pregunta)
    else doc largo
        CHK -> CHK: RecursiveTextChunker\n(~750 tokens, overlap configurable)
    end
    CHK --> ORQ: chunks[]
    ORQ -> DBS: UPDATE Estado='Chunked'
    
    ORQ -> ENR: Enrich(chunks, metadata)
    ENR --> ORQ: chunks con\n{categoria, tecnologia,\ndificultad, source, ...}
    
    loop Por cada chunk
        ORQ -> EMB: GenerateEmbedding(text)
        EMB -> LLM: POST /v1/embeddings\n(OpenAI shim, model=nomic-embed-text)\n+ Polly retry 3x backoff exp
        LLM --> EMB: vector[768]
        EMB --> ORQ: vector
    end
    ORQ -> DBS: UPDATE Estado='Embedded'
    
    ORQ -> VS: Upsert(points)
    VS -> VDB: PUT /collections/interview_questions/points\n{points: [{id, vector, payload}]}
    VDB --> VS: 200 OK
    VS --> ORQ: pointIds[]
    ORQ -> DBS: UPDATE ProcessingStatuses\nSET Estado='Stored',\nQdrantPointIds=@ids,\nChunksGenerated=@n,\nEmbeddingModel='nomic-embed-text'
end

ORQ -> MQ: Publish<RagProcesamientoCompletado>\n{BatchId, Processed,\nChunksGenerated, Timestamp}

RW --> OP: Worker termina

@enduml
```

**Notas:**
- Cualquier excepción en el bucle marca `Estado='Failed'` y `RetryCount++` (con `ErrorMessage`); en una corrida posterior los `Failed` con `RetryCount<N` vuelven a `Pending`.
- 768 dimensiones (nomic-embed-text), distancia `Cosine`, colección preseeded con ~29,371 vectores.

---

## SEQ-19 · Publicación de eventos MassTransit (cross-cutting)

**Caso de uso:** Patrón general de publicación de eventos. Aplica a `EntrevistaIniciada`, `RespuestaRecibida`, `SesionFinalizada`, `RagProcesamientoCompletado`, etc.
**Referencia código:** `src/SharedContracts/Events/`, `Services/InterviewService.cs:PublishSafeAsync`

```plantuml
@startuml SEQ-19-MassTransit
skinparam backgroundColor white
skinparam shadowing false
title SEQ-19 · Publicación de eventos MassTransit

participant API as "Interview API\n(o Worker)"
participant PE as "IPublishEndpoint\n(MassTransit)"
queue MQ as "RabbitMQ\n(Topic Exchange)"
participant SUB as "Suscriptor futuro\n(p. ej. analytics)"

API -> API: Construye record\n(EntrevistaIniciada / etc.)
API -> API: PublishSafeAsync(evento)

alt RabbitMQ disponible
    API -> PE: Publish<T>(evento)
    PE -> MQ: AMQP basic.publish\nexchange = SharedContracts.Events.<T>\nroutingKey = ""\n+ headers (MessageId,\nConversationId, SentTime)
    MQ --> PE: ack
    PE --> API: success
else RabbitMQ caído
    note right of API: ServiceExtensions registra\nNullPublishEndpoint como fallback
    API -> API: NullPublishEndpoint.Publish()\n→ no-op (log warning)
end

note over MQ
  Eventos definidos en SharedContracts:
  · EntrevistaIniciada
  · RespuestaRecibida
  · SesionFinalizada
  · RagProcesamientoCompletado
  · ScrapingDatosNuevos
  · IaEvaluacionLista
  · VozTranscripcion
end note

== Consumo (referencia, no implementado en Fase actual) ==
MQ -> SUB: AMQP basic.deliver
SUB -> SUB: Procesa evento\n(idempotente)

@enduml
```

**Nota:** los suscriptores son extensibles; actualmente solo se publica. La caída de RabbitMQ **no rompe** el flujo de entrevista gracias a `PublishSafeAsync`.

---

# 3. Diagramas de Actividad

> **Notación PlantUML usada (sintaxis "beta" / moderna):**
> - `start` / `stop` / `end` para inicio / fin
> - `:Acción;` para nodos de acción
> - `if (cond?) then (sí) ... else (no) ... endif` para decisiones
> - `repeat ... repeat while (cond?) is (sí) not (no)` para bucles
> - `fork ... fork again ... end fork` para concurrencia
> - `partition Nombre { ... }` para swimlanes

---

## ACT-01 · Ciclo de vida de la entrevista (E2E)

**Propósito:** vista de alto nivel del recorrido completo del usuario, desde que abre el wizard hasta que ve la evaluación.

```plantuml
@startuml ACT-01-CicloVidaEntrevista
skinparam backgroundColor white
skinparam shadowing false
title ACT-01 · Ciclo de vida de la entrevista

|Usuario|
start
:Login;
:Abrir /interview/setup;

|Frontend|
:GET /api/profiles/areas;

|Usuario|
:Seleccionar Área;

|Frontend|
:GET /api/profiles?areaId;

|Usuario|
:Seleccionar Perfil;
:Seleccionar Nivel\n(Junior / Mid / Senior);

|Frontend|
:GET /api/profiles/{id}/stack?level;

|Usuario|
:Marcar tecnologías\n(checkboxes);

if (¿al menos 1 tech?) then (no)
  :Mostrar error;
  stop
else (sí)
endif

|Frontend|
:POST /api/interviews/configure;

|API|
:Validar input + perfil;
:Qdrant: scroll 40 candidatos;
if (¿reranker enabled?) then (sí)
  :LLM rerank → top 10;
else (no)
endif
:Cargar 5 conductuales;
:Construir system prompt;
:Persistir sesión + system msg;
:LLM kickoff (primer turno);
:Persistir primer mensaje assistant;
:Publish EntrevistaIniciada;

|Frontend|
:Navegar a /interview/{id};

repeat
  |Usuario|
  :Leer mensaje del entrevistador;
  :Escribir respuesta;
  
  |Frontend|
  :POST /api/interviews/{id}/messages;
  
  |API|
  :Validar sesión + UsuarioId;
  :Persistir mensaje user;
  :Calcular forced turn (T1-T12);
  :LLM con retry escalonado (3 intentos);
  
  if (¿LLM falló 3 veces?) then (sí)
    |API|
    :DELETE último user msg;
    :502 al frontend;
    
    |Frontend|
    :Mostrar error de conexión;
    note right: Usuario puede reintentar\nsin duplicar
  else (no)
    |API|
    :Persistir mensaje assistant;
    :Detectar cierre\n([FIN_ENTREVISTA] o despedida);
    :Publish RespuestaRecibida;
    
    if (¿cierre detectado?) then (sí)
      :UPDATE Estado='Finalizada';
    else (no)
    endif
  endif
  
  |Usuario|
repeat while (¿continuar?\n(no finalizada Y\nno botón "Finalizar")) is (sí) not (no)

|Frontend|
:Navegar a /interview/{id}/results;
:POST /api/interviews/{id}/end;

|API|
if (¿ya finalizada con evaluación?) then (sí)
  :Devolver evaluación existente;
else (no)
  :Construir prompt evaluación;
  :LLM con JSON retry (3 intentos);
  if (¿JSON válido obtenido?) then (sí)
  else (no, fallback)
    :Evaluación stub\n{puntuacion: 0};
  endif
  :UPDATE Estado='Finalizada' + EvaluacionJson;
  :Publish SesionFinalizada;
endif

|Frontend|
:Renderizar puntuación,\nfortalezas, áreas de mejora;

|Usuario|
:Ver resultados;
stop

@enduml
```

---

## ACT-02 · Login con bloqueo por intentos

**Propósito:** lógica de autenticación con lockout configurable.

```plantuml
@startuml ACT-02-LoginLockout
skinparam backgroundColor white
skinparam shadowing false
title ACT-02 · Login con bloqueo por intentos

start
:Recibir {email, password};
:SELECT Usuario WHERE Email=@e AND Activo=1;

if (¿Usuario existe?) then (no)
  :INSERT LoginAttempts (Exito=0);
  :401 Unauthorized;
  stop
else (sí)
endif

if (¿BloqueadoHasta > now?) then (sí)
  :423 Locked\n"Cuenta bloqueada hasta @t";
  stop
else (no)
endif

:BCrypt.Verify(password, hash);

if (¿Verify ok?) then (sí)
  :INSERT LoginAttempts (Exito=1);
  :Generar JWT (60min) + RefreshToken (7d);
  :INSERT RefreshTokens;
  :INSERT AuditLogs (Login);
  :200 OK {token, refreshToken, user};
  stop
else (no)
  :INSERT LoginAttempts (Exito=0);
  :SELECT COUNT(*) intentos fallidos\núltimos 30 min;
  
  if (¿count >= 5?) then (sí)
    :UPDATE Usuarios\nSET BloqueadoHasta = now + 30min;
    :423 Locked;
  else (no)
    :401 Unauthorized\n(intentos restantes);
  endif
  stop
endif

@enduml
```

---

## ACT-03 · Auto-refresh JWT (interceptor de Axios)

**Propósito:** lógica del interceptor de respuesta que renueva tokens automáticamente.

```plantuml
@startuml ACT-03-AutoRefreshJWT
skinparam backgroundColor white
skinparam shadowing false
title ACT-03 · Auto-refresh JWT

start
:Request HTTP a /api/...;
:Recibir respuesta;

if (¿status == 401?) then (no)
  :Pasar respuesta al caller;
  stop
else (sí)
endif

if (¿request original era /auth/refresh?) then (sí)
  :Refresh token también expiró;
  :Limpiar localStorage;
  :Redirigir a /login;
  stop
else (no)
endif

if (¿refreshToken existe en localStorage?) then (no)
  :Limpiar localStorage;
  :Redirigir a /login;
  stop
else (sí)
endif

if (¿hay refresh ya en curso?) then (sí)
  :Esperar al refresh en curso\n(promise compartida);
else (no)
  :POST /api/auth/refresh\n{token, refreshToken}\ntimeout=120s;
  
  if (¿refresh ok?) then (sí)
    :localStorage.setItem(token, refreshToken);
  else (no)
    :Limpiar localStorage;
    :Redirigir a /login;
    stop
  endif
endif

:Reintentar request original\ncon Authorization: Bearer <nuevo>;
:Devolver respuesta al caller;
stop

@enduml
```

---

## ACT-04 · Schedule de turnos forzados T1-T12

**Propósito:** lógica determinista que decide qué instrucción inyectar en cada turno (núcleo de `SendMessageAsync`).

```plantuml
@startuml ACT-04-ForcedTurnSchedule
skinparam backgroundColor white
skinparam shadowing false
title ACT-04 · Schedule de turnos forzados

start
:turno = COUNT(InterviewMessage\nWHERE rol='assistant') + 1;

if (turno == 1?) then (sí)
  :forcedInstruction =\n"Saluda al candidato y\nformula la apertura libre\n(warm-up)";
elseif (2 <= turno <= 6?) then (sí)
  :forcedInstruction =\n"Formula la pregunta\nconductual #{turno-1}\ndel listado contextual";
elseif (7 <= turno <= 11?) then (sí)
  :forcedInstruction =\n"Cambia de tema técnico.\nNO repitas. Elige uno NUEVO\nde los 10 listados";
elseif (turno >= 12?) then (sí)
  :forcedInstruction =\n"Cierra con agradecimiento\ny devuelve [FIN_ENTREVISTA]";
else (?)
  :forcedInstruction = "" (sin forced);
endif

:Anexar forcedInstruction\nal FINAL del system prompt;

note right
  Importante: NO se inyecta como
  mensaje system trailing, sino que
  se concatena al final del system
  prompt original. Verificado en logs:
  el patrón trailing causaba EOS
  inmediato en Llama 3.1.
end note

:Continuar a invocación Ollama\n(con retry escalonado, ACT-05);
stop

@enduml
```

---

## ACT-05 · Retry escalonado del LLM

**Propósito:** estrategia de degradación progresiva ante respuestas vacías o errores.

```plantuml
@startuml ACT-05-LlmRetry
skinparam backgroundColor white
skinparam shadowing false
title ACT-05 · Retry escalonado del LLM

start
:Construir input estándar\n(system+forced + history + lastUser);

partition "Intento 1: full input" {
  :POST /api/chat (Ollama)\nT=0.7, num_ctx=16384,\ntimeout=120s;
}

if (¿respuesta no vacía y sin error?) then (sí)
  :Retornar respuesta;
  stop
else (no)
endif

partition "Intento 2: sin forced" {
  :Quitar forcedInstruction\ndel system prompt;
  :POST /api/chat;
}

if (¿respuesta ok?) then (sí)
  :Retornar respuesta;
  stop
else (no)
endif

partition "Intento 3: history truncado" {
  :Truncar historial a\nlos últimos 6 mensajes\n(mitiga overflow num_ctx);
  :POST /api/chat;
}

if (¿respuesta ok?) then (sí)
  :Retornar respuesta;
  stop
else (no)
endif

:DeleteMessageByOrdenAsync\n(borra el msg user recién persistido);

note right
  Esto permite al frontend
  reintentar sin generar
  mensajes duplicados.
end note

:Lanzar excepción\n→ controller responde 502 Bad Gateway;
stop

@enduml
```

---

## ACT-06 · Detección de cierre de entrevista

**Propósito:** lógica multinivel para identificar el final de la conversación.

```plantuml
@startuml ACT-06-DeteccionCierre
skinparam backgroundColor white
skinparam shadowing false
title ACT-06 · Detección de cierre de entrevista

start
:Recibir respuesta del LLM;

partition "Capa 1: Marcador explícito" {
  :Aplicar regex tolerante\n[FIN_ENTREVISTA];
  
  note right
    Acepta variantes:
    [FIN_ENTREVISTA]
    **FIN_ENTREVISTA**
    (Fin_Entrevista)
    "FIN ENTREVISTA"
    [fin entrevista]
  end note
  
  if (¿match?) then (sí)
    :estaFinalizada = true;
    :Limpiar marcador del texto\nantes de mostrar al usuario;
    stop
  else (no)
  endif
}

partition "Capa 2: Despedida heurística" {
  :Buscar señales de despedida\n("gracias", "fue un placer",\n"mucho éxito", "que te vaya bien", ...);
  :Contar señales encontradas;
  :Verificar ausencia de "?"\n(no hay pregunta abierta);
  
  if (¿>=2 señales Y sin "?"?) then (sí)
    :LooksLikeFarewell() = true;
    :estaFinalizada = true;
    stop
  else (no)
  endif
}

partition "Capa 3: Botón manual" {
  :estaFinalizada = false;
  
  note right
    El usuario también puede
    presionar "Finalizar" en la UI,
    lo cual dispara directamente
    POST /end (no pasa por aquí).
  end note
}

stop

@enduml
```

---

## ACT-07 · Evaluación final con JSON retry

**Propósito:** generación robusta de la evaluación con tres niveles de fallback.

```plantuml
@startuml ACT-07-EvaluacionRetry
skinparam backgroundColor white
skinparam shadowing false
title ACT-07 · Evaluación final con JSON retry

start

if (¿Estado='Finalizada' Y\nEvaluacionJson != null?) then (sí)
  :Retornar evaluación existente\n(idempotente);
  stop
else (no)
endif

:SELECT InterviewMessages\nORDER BY Orden;
:Construir evaluationPrompt\n(criterios + historial);

partition "Intento 1: prompt estándar" {
  :POST /api/chat (Ollama)\nT=0.3 (precisión > creatividad);
  :Recibir respuesta;
  :TryParse JSON;
  if (¿JSON válido?) then (sí)
    :evaluacion = parsed;
    :goto persist;
  else (no)
  endif
}

partition "Intento 2: instrucción explícita" {
  :Reforzar prompt:\n"Responde SOLO con JSON válido.\nNo agregues texto antes ni después.";
  :POST /api/chat;
  :TryParse JSON;
  if (¿válido?) then (sí)
    :evaluacion = parsed;
    :goto persist;
  else (no)
  endif
}

partition "Intento 3: extracción regex" {
  :POST /api/chat;
  :Extraer subcadena entre {...}\ncon regex;
  :TryParse JSON;
  if (¿válido?) then (sí)
    :evaluacion = parsed;
    :goto persist;
  else (no)
  endif
}

partition "Fallback: stub" {
  :evaluacion = {\n  puntuacionGeneral: 0,\n  resumen: "Error en evaluación",\n  fortalezas: [],\n  areasDeMejora: []\n};
}

label persist
:UPDATE InterviewSession\nSET Estado='Finalizada',\nEvaluacionJson=@j,\nFechaFin=now;
:Publish SesionFinalizada;
:Retornar evaluación;
stop

@enduml
```

---

## ACT-08 · Pipeline de Scraping

**Propósito:** orquestación de los 33 scrapers concretos con dedup, filtrado de idioma y reconciliación de catálogo.

```plantuml
@startuml ACT-08-PipelineScraping
skinparam backgroundColor white
skinparam shadowing false
title ACT-08 · Pipeline de Scraping

start
:Worker arranca\n(BackgroundService.ExecuteAsync);
:INSERT ScrapingJobs\n(Estado='InProgress');

:Cargar scrapers habilitados\nde EnabledScrapers (config);

repeat :Por cada IScraper habilitado;
  
  repeat :Por cada URL en SourceUrls;
    
    :Esperar rate limit\n(1-3 s);
    :Rotar User-Agent;
    :GET <url>;
    
    if (¿HTTP 2xx?) then (no)
      :Polly retry (3x backoff);
      if (¿reintento ok?) then (no)
        :Log error;
        :Skip URL;
      else (sí)
      endif
    else (sí)
    endif
    
    :HtmlAgilityPack parse;
    :Extraer Q&A blocks;
    
    repeat :Por cada Q&A extraído;
      :Normalizar texto\n(lowercase, sin artículos,\nsin puntuación);
      :Detectar idioma;
      
      if (¿idioma ∈ {es, en}?) then (no)
        :skip (rechaza pt);
      else (sí)
        :Hash SHA-256\n(QuestionFingerprint);
        :SELECT 1 FROM ScrapedQuestions\nWHERE Hash=@h;
        
        if (¿ya existe?) then (sí)
          :skip (dedup hit);
        else (no)
          :Classifier:\nclasificar por categoría,\ntecnología, dificultad;
          :INSERT ScrapedQuestions;
        endif
      endif
    repeat while (¿más Q&A?)
    
  repeat while (¿más URLs?)
  
  :Acumular stats por scraper;

repeat while (¿más scrapers?)

:Aplicar filtros\nIncludeTechnologies /\nExcludeTechnologies\n(post-clasificación);

:UPDATE ScrapingJobs\nSET Estado='Completed';

partition "Catalog Reconciliation (cross-DB)" {
  :Conectar a UsersDB\n(ConnectionStrings__UsersConnection);
  :UPDATE Technologies\nSET IsScraped=1,\nLastScrapedAt=GETUTCDATE()\nWHERE NombreNormalizado IN\n(SELECT DISTINCT Tecnologia\nFROM ScrapedQuestions);
}

:Worker termina\n(restart: "no");
stop

@enduml
```

---

## ACT-09 · Procesamiento RAG (state machine)

**Propósito:** ciclo de vida de cada pregunta en el pipeline RAG (`ProcessingState` enum).

```plantuml
@startuml ACT-09-RagStateMachine
skinparam backgroundColor white
skinparam shadowing false
title ACT-09 · Procesamiento RAG (estado de cada pregunta)

state "Pending" as P
state "Cleaned" as C
state "Chunked" as CH
state "Embedded" as E
state "Stored" as S
state "Failed" as F
state "Skipped" as SK

[*] --> P : INSERT ProcessingStatuses\n(al detectar pregunta nueva)

P --> C : HtmlTextCleaner OK
P --> SK : tokens < MinTokensForContent\nO contenido inválido
P --> F : excepción + retries agotados

C --> CH : Chunker OK\n(InterviewQuestion / Recursive)
C --> F : excepción

CH --> E : Embedding OK\n(Ollama nomic-embed-text)
CH --> F : LLM error + retries\nPolly agotados

E --> S : Qdrant upsert OK
E --> F : Qdrant error

S --> [*] : éxito final
SK --> [*] : skip

F --> P : retry manual\n(siguiente run del worker\nsi RetryCount < N)
F --> [*] : descarte (RetryCount >= N)

note right of F
  Cada transición a Failed
  registra ErrorMessage y
  RetryCount++ en
  ProcessingStatuses.
end note

note right of S
  Stored guarda QdrantPointIds
  y EmbeddingModel
  ('nomic-embed-text').
end note

@enduml
```

---

## ACT-10 · Reconciliación del catálogo (post-scraping)

**Propósito:** sincronización cross-DB que marca tecnologías como `IsScraped=1` para que el frontend pueda mostrar el badge correspondiente en el wizard.

```plantuml
@startuml ACT-10-CatalogReconciliation
skinparam backgroundColor white
skinparam shadowing false
title ACT-10 · Reconciliación del catálogo

|Scraping Worker|
start
:Pipeline de scraping termina\n(SCR-08 / ACT-08);

:Resolver IConfiguration;
:Leer ConnectionStrings__UsersConnection;

if (¿connection string presente?) then (no)
  :Log warning\n"Reconciliación deshabilitada";
  stop
else (sí)
endif

|InterviewSimulator DB|
:SELECT DISTINCT Tecnologia\nFROM ScrapedQuestions;
:Devolver lista de techs presentes;

|Scraping Worker|
:Normalizar nombres\n(lowercase, trim);

|UsersDB|
:UPDATE Technologies\nSET IsScraped=1,\n    LastScrapedAt=GETUTCDATE()\nWHERE LOWER(Nombre) IN (...);

note right
  Es un UPDATE cross-database
  desde el worker, no via API.
  Por eso el docker-compose
  inyecta explícitamente
  ConnectionStrings__UsersConnection
  en el servicio scraping-worker.
end note

|Scraping Worker|
:Log "Reconciliación completada:\n@n tecnologías marcadas";
stop

@enduml
```

---

# Apéndice: Cómo entregar diagramas en una tesis

1. **Para tesis impresa / PDF**: renderizar PlantUML a PNG (300 DPI mínimo) o SVG. Comando:
   ```
   java -jar plantuml.jar -tpng -DPLANTUML_LIMIT_SIZE=8192 SEQ-10-ConfigurarEntrevista.puml
   ```

2. **Para edición posterior** (si su asesor pide cambios visuales): renderizar a SVG, abrir en Inkscape o Illustrator, ajustar tipografía y colores manteniendo el contenido.

3. **Numeración recomendada en la tesis**: usar el ID del diagrama (ej. `Figura V.10 — Diagrama de secuencia: Configurar entrevista (SEQ-10)`).

4. **Pie de figura sugerido**: incluir siempre la referencia al código fuente (`Services/InterviewService.cs:ConfigureInterviewAsync`) para que el lector pueda verificar la fidelidad del diagrama respecto a la implementación.

5. **Verificación cruzada**: cada diagrama declara su `Referencia código`. Antes de imprimir, vale la pena abrir esos archivos y confirmar que las firmas / nombres siguen vigentes (el código evoluciona; los diagramas no).

---

**Autor:** generado automáticamente a partir del análisis del repositorio en `/home/angel/InterviewSimulator/` (mayo 2026).
**Total de diagramas:** 19 secuencia + 10 actividad = **29 diagramas UML**.
