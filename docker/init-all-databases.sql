-- =====================================================
-- Inicialización unificada de bases de datos
-- Monorepo: InterviewSimulator
--
-- Este script:
--   1. Crea UsersDB (Interview_TT) con todas sus tablas, roles,
--      usuario admin seed, y las tablas InterviewSessions/InterviewMessages.
--   2. Crea la base de datos InterviewSimulator (Scraping_module).
--      Las tablas de este esquema se crean automáticamente por los
--      DbContext de Scraping.Data / RAG.Data (EF Core EnsureCreated)
--      al arrancar los workers, para evitar duplicar definiciones.
-- =====================================================

-- ══════════════════════════════════════════════════════
-- 1. UsersDB
-- ══════════════════════════════════════════════════════
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = N'UsersDB')
BEGIN
    CREATE DATABASE UsersDB;
END
GO

USE UsersDB;
GO

-- ── Tabla Roles ─────────────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Roles')
BEGIN
    CREATE TABLE Roles (
        Id          INT IDENTITY(1,1) PRIMARY KEY,
        Nombre      NVARCHAR(50)  NOT NULL,
        Descripcion NVARCHAR(200) NULL,
        CONSTRAINT UQ_Roles_Nombre UNIQUE (Nombre)
    );

    INSERT INTO Roles (Nombre, Descripcion) VALUES
        ('Admin', 'Administrador del sistema'),
        ('User',  'Usuario estándar');
END
GO

-- ── Tabla Usuarios ──────────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Usuarios')
BEGIN
    CREATE TABLE Usuarios (
        Id                  UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        Nombre              NVARCHAR(100) NOT NULL,
        Email               NVARCHAR(255) NOT NULL,
        PasswordHash        NVARCHAR(500) NOT NULL,
        RolId               INT           NOT NULL,
        Activo              BIT           NOT NULL DEFAULT 1,
        Bloqueado           BIT           NOT NULL DEFAULT 0,
        FechaCreacion       DATETIME      NOT NULL DEFAULT GETDATE(),
        FechaActualizacion  DATETIME      NULL,
        UltimoAcceso        DATETIME      NULL,
        IntentosLogin       INT           NOT NULL DEFAULT 0,
        FechaBloqueo        DATETIME      NULL,
        CONSTRAINT UQ_Usuarios_Email UNIQUE (Email),
        CONSTRAINT FK_Usuarios_Roles FOREIGN KEY (RolId) REFERENCES Roles(Id)
    );

    -- Usuario admin por defecto (password: Admin123!)
    INSERT INTO Usuarios (Id, Nombre, Email, PasswordHash, RolId, Activo, Bloqueado, IntentosLogin)
    VALUES (
        NEWID(),
        'Administrador del Sistema',
        'admin@sistema.com',
        '$2a$11$1Vp88yPDzp1TIe56lBHsX.2NKzOkF7MIRa/DyewjDewlRwDfa7xeK',
        1, 1, 0, 0
    );
END
GO

-- ── Tabla RefreshTokens ─────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'RefreshTokens')
BEGIN
    CREATE TABLE RefreshTokens (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        UsuarioId       UNIQUEIDENTIFIER NOT NULL,
        Token           NVARCHAR(500) NOT NULL,
        FechaExpiracion DATETIME      NOT NULL,
        FechaCreacion   DATETIME      NOT NULL DEFAULT GETDATE(),
        Revocado        BIT           NOT NULL DEFAULT 0,
        FechaRevocacion DATETIME      NULL,
        ReemplazadoPor  NVARCHAR(500) NULL,
        DireccionIP     NVARCHAR(50)  NULL,
        UserAgent       NVARCHAR(500) NULL,
        CONSTRAINT FK_RefreshTokens_Usuarios FOREIGN KEY (UsuarioId)
            REFERENCES Usuarios(Id) ON DELETE CASCADE
    );
END
GO

-- ── Tabla AuditLogs ─────────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AuditLogs')
BEGIN
    CREATE TABLE AuditLogs (
        Id                BIGINT IDENTITY(1,1) PRIMARY KEY,
        UsuarioId         UNIQUEIDENTIFIER NULL,
        Accion            NVARCHAR(100) NOT NULL,
        Entidad           NVARCHAR(100) NULL,
        EntidadId         NVARCHAR(100) NULL,
        ValoresAnteriores NVARCHAR(MAX) NULL,
        ValoresNuevos     NVARCHAR(MAX) NULL,
        DireccionIP       NVARCHAR(50)  NULL,
        UserAgent         NVARCHAR(500) NULL,
        Fecha             DATETIME      NOT NULL DEFAULT GETDATE(),
        CONSTRAINT FK_AuditLogs_Usuarios FOREIGN KEY (UsuarioId)
            REFERENCES Usuarios(Id) ON DELETE SET NULL
    );
END
GO

-- ── Tabla LoginAttempts ─────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'LoginAttempts')
BEGIN
    CREATE TABLE LoginAttempts (
        Id           BIGINT IDENTITY(1,1) PRIMARY KEY,
        Email        NVARCHAR(255) NOT NULL,
        Exitoso      BIT           NOT NULL,
        DireccionIP  NVARCHAR(50)  NULL,
        UserAgent    NVARCHAR(500) NULL,
        MensajeError NVARCHAR(500) NULL,
        Fecha        DATETIME      NOT NULL DEFAULT GETDATE()
    );
END
GO

-- ── Vista vw_UsuariosActivos ────────────────────────
IF EXISTS (SELECT * FROM sys.views WHERE name = 'vw_UsuariosActivos')
    DROP VIEW vw_UsuariosActivos;
GO

CREATE VIEW vw_UsuariosActivos AS
SELECT
    u.Id,
    u.Nombre,
    u.Email,
    r.Nombre AS Rol,
    u.Activo,
    u.FechaCreacion,
    u.UltimoAcceso
FROM Usuarios u
INNER JOIN Roles r ON u.RolId = r.Id
WHERE u.Activo = 1;
GO

-- ── Tabla InterviewSessions ─────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'InterviewSessions')
BEGIN
    CREATE TABLE InterviewSessions (
        Id                 UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID() PRIMARY KEY,
        UsuarioId          UNIQUEIDENTIFIER NOT NULL,
        TipoEntrevista     NVARCHAR(20)     NOT NULL,
        Tecnologia         NVARCHAR(50)     NULL,
        Nivel              NVARCHAR(20)     NOT NULL,
        Estado             NVARCHAR(20)     NOT NULL DEFAULT 'EnCurso',
        SystemPrompt       NVARCHAR(MAX)    NOT NULL,
        ContextoRecuperado NVARCHAR(MAX)    NULL,
        FechaInicio        DATETIME         NOT NULL DEFAULT GETDATE(),
        FechaFin           DATETIME         NULL,
        EvaluacionJson     NVARCHAR(MAX)    NULL,
        DuracionMinutos    INT              NOT NULL DEFAULT 30,
        CONSTRAINT FK_InterviewSessions_Usuarios FOREIGN KEY (UsuarioId)
            REFERENCES Usuarios(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_InterviewSessions_UsuarioId ON InterviewSessions(UsuarioId);
    CREATE INDEX IX_InterviewSessions_Estado ON InterviewSessions(Estado);
END
GO

-- ── Tabla InterviewMessages ─────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'InterviewMessages')
BEGIN
    CREATE TABLE InterviewMessages (
        Id            BIGINT IDENTITY(1,1) PRIMARY KEY,
        SessionId     UNIQUEIDENTIFIER NOT NULL,
        Rol           NVARCHAR(20)     NOT NULL,
        Contenido     NVARCHAR(MAX)    NOT NULL,
        Orden         INT              NOT NULL,
        FechaCreacion DATETIME         NOT NULL DEFAULT GETDATE(),
        CONSTRAINT FK_InterviewMessages_Sessions FOREIGN KEY (SessionId)
            REFERENCES InterviewSessions(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_InterviewMessages_SessionId_Orden ON InterviewMessages(SessionId, Orden);
END
GO

-- ══════════════════════════════════════════════════════
-- Sistema de Perfiles de TI (Fase 1)
-- ══════════════════════════════════════════════════════

-- ── Tabla ITAreas ───────────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ITAreas')
BEGIN
    CREATE TABLE ITAreas (
        Id       INT IDENTITY(1,1) PRIMARY KEY,
        Name     NVARCHAR(100) NOT NULL,
        ColorHex NVARCHAR(7)   NOT NULL,
        CONSTRAINT UQ_ITAreas_Name UNIQUE (Name)
    );
END
GO

-- ── Tabla ITProfiles ────────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ITProfiles')
BEGIN
    CREATE TABLE ITProfiles (
        Id          INT IDENTITY(1,1) PRIMARY KEY,
        Name        NVARCHAR(150)  NOT NULL,
        Icon        NVARCHAR(10)   NOT NULL,
        Description NVARCHAR(1000) NOT NULL,
        ITAreaId    INT            NOT NULL,
        CONSTRAINT FK_ITProfiles_ITAreas FOREIGN KEY (ITAreaId)
            REFERENCES ITAreas(Id) ON DELETE NO ACTION,
        CONSTRAINT UQ_ITProfiles_Area_Name UNIQUE (ITAreaId, Name)
    );
    CREATE INDEX IX_ITProfiles_ITAreaId ON ITProfiles(ITAreaId);
END
GO

-- ── Tabla Technologies ──────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Technologies')
BEGIN
    CREATE TABLE Technologies (
        Id                INT IDENTITY(1,1) PRIMARY KEY,
        Name              NVARCHAR(100)  NOT NULL,
        Category          NVARCHAR(50)   NOT NULL,
        ScrapingKeywords  NVARCHAR(1000) NULL,
        IsScraped         BIT            NOT NULL DEFAULT 0,
        LastScrapedAt     DATETIME       NULL,
        CONSTRAINT UQ_Technologies_Name UNIQUE (Name)
    );
END
GO

-- ── Tabla ProfileTechnologies (N:M) ─────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ProfileTechnologies')
BEGIN
    CREATE TABLE ProfileTechnologies (
        ITProfileId   INT NOT NULL,
        TechnologyId  INT NOT NULL,
        IsCore        BIT NOT NULL DEFAULT 0,
        MinLevel      INT NOT NULL DEFAULT 0,
        CONSTRAINT PK_ProfileTechnologies PRIMARY KEY (ITProfileId, TechnologyId),
        CONSTRAINT FK_ProfileTechnologies_ITProfiles FOREIGN KEY (ITProfileId)
            REFERENCES ITProfiles(Id) ON DELETE CASCADE,
        CONSTRAINT FK_ProfileTechnologies_Technologies FOREIGN KEY (TechnologyId)
            REFERENCES Technologies(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_ProfileTechnologies_TechnologyId ON ProfileTechnologies(TechnologyId);
END
GO

-- ── Tabla ProfileLevels ─────────────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ProfileLevels')
BEGIN
    CREATE TABLE ProfileLevels (
        Id           INT IDENTITY(1,1) PRIMARY KEY,
        ITProfileId  INT NOT NULL,
        Level        INT NOT NULL,  -- 0=Junior, 1=Mid, 2=Senior
        CONSTRAINT FK_ProfileLevels_ITProfiles FOREIGN KEY (ITProfileId)
            REFERENCES ITProfiles(Id) ON DELETE CASCADE,
        CONSTRAINT UQ_ProfileLevels_Profile_Level UNIQUE (ITProfileId, Level)
    );
END
GO

-- ── Tabla ProfileCertifications ─────────────────────
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ProfileCertifications')
BEGIN
    CREATE TABLE ProfileCertifications (
        Id           INT IDENTITY(1,1) PRIMARY KEY,
        ITProfileId  INT NOT NULL,
        Name         NVARCHAR(200) NOT NULL,
        CONSTRAINT FK_ProfileCertifications_ITProfiles FOREIGN KEY (ITProfileId)
            REFERENCES ITProfiles(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_ProfileCertifications_ITProfileId ON ProfileCertifications(ITProfileId);
END
GO

-- ── Tabla InterviewSessionTechnologies (junction, se usa en Fase 2) ──
IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'InterviewSessionTechnologies')
BEGIN
    CREATE TABLE InterviewSessionTechnologies (
        InterviewSessionId  UNIQUEIDENTIFIER NOT NULL,
        TechnologyId        INT NOT NULL,
        CONSTRAINT PK_InterviewSessionTechnologies PRIMARY KEY (InterviewSessionId, TechnologyId),
        CONSTRAINT FK_InterviewSessionTechnologies_Sessions FOREIGN KEY (InterviewSessionId)
            REFERENCES InterviewSessions(Id) ON DELETE CASCADE,
        CONSTRAINT FK_InterviewSessionTechnologies_Technologies FOREIGN KEY (TechnologyId)
            REFERENCES Technologies(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_InterviewSessionTechnologies_TechnologyId
        ON InterviewSessionTechnologies(TechnologyId);
END
GO

-- ── ALTER InterviewSessions: nullable en Fase 1; obligatorio en Fase 2 ──
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'InterviewSessions' AND COLUMN_NAME = 'ITProfileId'
)
BEGIN
    ALTER TABLE InterviewSessions ADD ITProfileId INT NULL;
    ALTER TABLE InterviewSessions
        ADD CONSTRAINT FK_InterviewSessions_ITProfiles FOREIGN KEY (ITProfileId)
        REFERENCES ITProfiles(Id) ON DELETE SET NULL;
END
GO

-- ── ALTER InterviewSessions: persona del entrevistador (Prototipo IV, voz) ──
-- Nombre, género y voz se sortean juntos al configurar la sesión y se guardan.
-- Nullable porque las sesiones creadas antes del módulo de voz no los tienen.
-- Guardar VozSid es lo que permite regenerar el audio idéntico de una sesión.
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'InterviewSessions' AND COLUMN_NAME = 'EntrevistadorNombre'
)
BEGIN
    ALTER TABLE InterviewSessions ADD
        EntrevistadorNombre NVARCHAR(50) NULL,
        EntrevistadorGenero NVARCHAR(10) NULL,
        VozSid              INT          NULL;
END
GO

PRINT 'UsersDB inicializada correctamente.';
GO

-- ══════════════════════════════════════════════════════
-- 2. InterviewSimulator (Scraping_module)
-- ══════════════════════════════════════════════════════
-- Creamos la base de datos. Las tablas del scraping (ScrapedSources,
-- ScrapedQuestions, ScrapedDocuments, ScrapingJobs, ProcessingStatuses)
-- las materializa EF Core cuando arrancan los workers.
-- Las tablas de BehavioralQuestions + seed de 50 preguntas se crean aquí
-- para que interview-api tenga data behavioral disponible inmediatamente,
-- sin esperar a que corra el scraping-worker.
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = N'InterviewSimulator')
BEGIN
    CREATE DATABASE InterviewSimulator;
END
GO

PRINT 'Base de datos InterviewSimulator creada.';
GO
USE InterviewSimulator;
GO

-- ── Tablas del Scraping_module (ScrapingDbContext) ──────
-- EnsureCreated no crea tablas si la DB ya existe, así que las creamos aquí.

IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ScrapedSources')
BEGIN
    CREATE TABLE ScrapedSources (
        Id                      INT IDENTITY(1,1) PRIMARY KEY,
        Name                    NVARCHAR(100)  NOT NULL,
        BaseUrl                 NVARCHAR(500)  NOT NULL,
        SourceType              INT            NOT NULL,
        IsActive                BIT            NOT NULL DEFAULT 1,
        ScrapingFrequencyHours  INT            NOT NULL DEFAULT 24,
        LastScrapedAt           DATETIME2      NULL,
        CreatedAt               DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        Notes                   NVARCHAR(500)  NULL
    );
    CREATE UNIQUE INDEX IX_ScrapedSources_Name ON ScrapedSources(Name);
    PRINT 'Tabla ScrapedSources creada.';
END
GO

IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ScrapedQuestions')
BEGIN
    CREATE TABLE ScrapedQuestions (
        Id                      INT IDENTITY(1,1) PRIMARY KEY,
        SourceId                INT            NOT NULL,
        QuestionText            NVARCHAR(2000) NOT NULL,
        QuestionTextNormalized  NVARCHAR(2000) NOT NULL,
        Category                INT            NOT NULL,
        Subcategory             NVARCHAR(200)  NULL,
        DifficultyLevel         INT            NOT NULL,
        Tags                    NVARCHAR(500)  NULL,
        OriginalLanguage        NVARCHAR(10)   NOT NULL DEFAULT 'en',
        SourceUrl               NVARCHAR(1000) NULL,
        AnswerText              NVARCHAR(MAX)  NULL,
        Technology              NVARCHAR(100)  NULL,
        RawContent              NVARCHAR(MAX)  NULL,
        IsActive                BIT            NOT NULL DEFAULT 1,
        IsDuplicate             BIT            NOT NULL DEFAULT 0,
        DuplicateOfId           INT            NULL,
        HashFingerprint         NVARCHAR(64)   NOT NULL,
        ScrapedAt               DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedAt               DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        UpdatedAt               DATETIME2      NULL,
        CONSTRAINT FK_ScrapedQuestions_Source FOREIGN KEY (SourceId)
            REFERENCES ScrapedSources(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_ScrapedQuestions_DuplicateOf FOREIGN KEY (DuplicateOfId)
            REFERENCES ScrapedQuestions(Id) ON DELETE NO ACTION
    );
    CREATE UNIQUE INDEX IX_ScrapedQuestions_Hash ON ScrapedQuestions(HashFingerprint);
    CREATE INDEX IX_ScrapedQuestions_Category ON ScrapedQuestions(Category);
    CREATE INDEX IX_ScrapedQuestions_DifficultyLevel ON ScrapedQuestions(DifficultyLevel);
    CREATE INDEX IX_ScrapedQuestions_Technology ON ScrapedQuestions(Technology);
    PRINT 'Tabla ScrapedQuestions creada.';
END
GO

IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ScrapedDocuments')
BEGIN
    CREATE TABLE ScrapedDocuments (
        Id                          INT IDENTITY(1,1) PRIMARY KEY,
        SourceId                    INT            NOT NULL,
        Title                       NVARCHAR(500)  NOT NULL,
        Content                     NVARCHAR(MAX)  NOT NULL,
        ContentNormalized           NVARCHAR(500)  NOT NULL,
        Category                    INT            NOT NULL,
        Subcategory                 NVARCHAR(200)  NULL,
        Tags                        NVARCHAR(1000) NULL,
        SourceUrl                   NVARCHAR(1000) NOT NULL,
        SourceSite                  NVARCHAR(200)  NOT NULL,
        Language                    NVARCHAR(10)   NOT NULL DEFAULT 'en',
        ContentType                 INT            NOT NULL,
        Difficulty                  INT            NOT NULL,
        Technology                  NVARCHAR(100)  NULL,
        WordCount                   INT            NOT NULL DEFAULT 0,
        ChunkIndex                  INT            NOT NULL DEFAULT 0,
        ParentDocumentId            INT            NULL,
        HashFingerprint             NVARCHAR(64)   NOT NULL,
        IsActive                    BIT            NOT NULL DEFAULT 1,
        IsDuplicate                 BIT            NOT NULL DEFAULT 0,
        DuplicateOfId               INT            NULL,
        ClassificationConfidence    FLOAT          NOT NULL DEFAULT 0,
        ScrapedAt                   DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedAt                   DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        UpdatedAt                   DATETIME2      NULL,
        CONSTRAINT FK_ScrapedDocuments_Source FOREIGN KEY (SourceId)
            REFERENCES ScrapedSources(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_ScrapedDocuments_Parent FOREIGN KEY (ParentDocumentId)
            REFERENCES ScrapedDocuments(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_ScrapedDocuments_DuplicateOf FOREIGN KEY (DuplicateOfId)
            REFERENCES ScrapedDocuments(Id) ON DELETE NO ACTION
    );
    CREATE UNIQUE INDEX IX_ScrapedDocuments_Hash ON ScrapedDocuments(HashFingerprint);
    CREATE INDEX IX_ScrapedDocuments_Category ON ScrapedDocuments(Category);
    CREATE INDEX IX_ScrapedDocuments_ContentType ON ScrapedDocuments(ContentType);
    CREATE INDEX IX_ScrapedDocuments_Difficulty ON ScrapedDocuments(Difficulty);
    CREATE INDEX IX_ScrapedDocuments_Technology ON ScrapedDocuments(Technology);
    CREATE INDEX IX_ScrapedDocuments_Language ON ScrapedDocuments(Language);
    CREATE INDEX IX_ScrapedDocuments_SourceSite ON ScrapedDocuments(SourceSite);
    CREATE INDEX IX_ScrapedDocuments_Category_Tech_Lang ON ScrapedDocuments(Category, Technology, Language);
    PRINT 'Tabla ScrapedDocuments creada.';
END
GO

IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ScrapingJobs')
BEGIN
    CREATE TABLE ScrapingJobs (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        SourceId        INT            NOT NULL,
        StartedAt       DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        FinishedAt      DATETIME2      NULL,
        Status          INT            NOT NULL DEFAULT 0,
        QuestionsFound  INT            NOT NULL DEFAULT 0,
        QuestionsNew    INT            NOT NULL DEFAULT 0,
        DocumentsFound  INT            NOT NULL DEFAULT 0,
        DocumentsNew    INT            NOT NULL DEFAULT 0,
        ErrorMessage    NVARCHAR(MAX)  NULL,
        CreatedAt       DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_ScrapingJobs_Source FOREIGN KEY (SourceId)
            REFERENCES ScrapedSources(Id) ON DELETE NO ACTION
    );
    CREATE INDEX IX_ScrapingJobs_Status ON ScrapingJobs(Status);
    CREATE INDEX IX_ScrapingJobs_StartedAt ON ScrapingJobs(StartedAt);
    PRINT 'Tabla ScrapingJobs creada.';
END
GO

IF NOT EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'ProcessingStatuses')
BEGIN
    CREATE TABLE ProcessingStatuses (
        Id                      INT IDENTITY(1,1) PRIMARY KEY,
        ScrapedQuestionId       INT            NOT NULL,
        State                   INT            NOT NULL DEFAULT 0,
        ChunksGenerated         INT            NOT NULL DEFAULT 0,
        EmbeddingModel          NVARCHAR(100)  NULL,
        QdrantCollectionName    NVARCHAR(100)  NULL,
        QdrantPointIds          NVARCHAR(MAX)  NULL,
        ProcessedAt             DATETIME2      NULL,
        ErrorMessage            NVARCHAR(MAX)  NULL,
        RetryCount              INT            NOT NULL DEFAULT 0,
        CreatedAt               DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),
        UpdatedAt               DATETIME2      NULL
    );
    CREATE UNIQUE INDEX IX_ProcessingStatuses_QuestionId ON ProcessingStatuses(ScrapedQuestionId);
    CREATE INDEX IX_ProcessingStatuses_State ON ProcessingStatuses(State);
    PRINT 'Tabla ProcessingStatuses creada.';
END
GO

-- ── Seed de 50 preguntas conductuales ────────────────
-- Idempotente: verifica si ya hay datos antes de insertar.
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'BehavioralQuestions')
BEGIN
    -- Las tablas las crea EF Core (EnsureCreated en el scraping-worker).
    -- Si el worker no ha corrido aún, creamos las tablas aquí.
    CREATE TABLE BehavioralQuestions (
        Id               INT IDENTITY(1,1) PRIMARY KEY,
        QuestionText     NVARCHAR(500)  NOT NULL,
        Category         NVARCHAR(100)  NOT NULL,
        Competency       NVARCHAR(200)  NOT NULL,
        EvaluationMethod NVARCHAR(50)   NOT NULL DEFAULT 'STAR',
        Difficulty       NVARCHAR(20)   NOT NULL DEFAULT 'Junior',
        IsActive         BIT            NOT NULL DEFAULT 1,
        CreatedAt        DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_BehavioralQuestions_Category ON BehavioralQuestions(Category);
    CREATE INDEX IX_BehavioralQuestions_Difficulty ON BehavioralQuestions(Difficulty);
    CREATE INDEX IX_BehavioralQuestions_Cat_Diff ON BehavioralQuestions(Category, Difficulty);

    CREATE TABLE EvaluationCriteria (
        Id                     INT IDENTITY(1,1) PRIMARY KEY,
        BehavioralQuestionId   INT NOT NULL,
        CriteriaText           NVARCHAR(500) NOT NULL,
        Weight                 INT NOT NULL DEFAULT 1,
        OrderIndex             INT NOT NULL DEFAULT 0,
        CONSTRAINT FK_EvalCriteria_BQ FOREIGN KEY (BehavioralQuestionId)
            REFERENCES BehavioralQuestions(Id) ON DELETE CASCADE
    );

    CREATE TABLE RedFlags (
        Id                     INT IDENTITY(1,1) PRIMARY KEY,
        BehavioralQuestionId   INT NOT NULL,
        FlagText               NVARCHAR(500) NOT NULL,
        CONSTRAINT FK_RedFlags_BQ FOREIGN KEY (BehavioralQuestionId)
            REFERENCES BehavioralQuestions(Id) ON DELETE CASCADE
    );

    CREATE TABLE ExampleAnswers (
        Id                     INT IDENTITY(1,1) PRIMARY KEY,
        BehavioralQuestionId   INT NOT NULL,
        AnswerText             NVARCHAR(MAX) NOT NULL,
        Score                  INT NOT NULL DEFAULT 9,
        CONSTRAINT FK_ExampleAnswers_BQ FOREIGN KEY (BehavioralQuestionId)
            REFERENCES BehavioralQuestions(Id) ON DELETE CASCADE
    );
END
GO

-- Solo insertar si la tabla está vacía
IF NOT EXISTS (SELECT 1 FROM BehavioralQuestions)
BEGIN
    SET IDENTITY_INSERT BehavioralQuestions ON;

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (1, N'Cuéntame sobre una ocasión en la que tuviste que trabajar con un compañero de equipo difícil. ¿Cómo lo manejaste?', N'Resolución de conflictos', N'Manejo de relaciones interpersonales', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (2, N'Describe una situación en la que tuviste un desacuerdo técnico con un compañero sobre cómo implementar algo. ¿Cómo lo resolvieron?', N'Resolución de conflictos', N'Negociación técnica', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (3, N'Háblame de una vez en la que recibiste críticas sobre tu trabajo. ¿Cómo reaccionaste?', N'Resolución de conflictos', N'Receptividad al feedback', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (4, N'¿Puedes describir una situación en la que tuviste que mediar entre dos compañeros que no estaban de acuerdo?', N'Resolución de conflictos', N'Mediación y diplomacia', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (5, N'Cuéntame sobre un proyecto en equipo donde contribuiste significativamente al éxito del grupo.', N'Trabajo en equipo', N'Colaboración efectiva', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (6, N'Describe una situación en la que tuviste que aprender algo completamente nuevo en poco tiempo para completar un proyecto.', N'Aprendizaje continuo', N'Capacidad de aprendizaje rápido', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (7, N'¿Alguna vez tuviste que enseñarle algo técnico a alguien que no entendía? ¿Cómo lo hiciste?', N'Comunicación', N'Comunicación técnica y enseñanza', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (8, N'Háblame de una vez en la que un proyecto no salió como esperabas. ¿Qué pasó y qué aprendiste?', N'Manejo del fracaso', N'Resiliencia y aprendizaje del error', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (9, N'Describe una situación en la que tuviste que manejar múltiples tareas o proyectos al mismo tiempo. ¿Cómo te organizaste?', N'Gestión del tiempo', N'Organización y priorización', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (10, N'¿Puedes contarme sobre una vez en la que tomaste la iniciativa para mejorar algo que no era tu responsabilidad?', N'Iniciativa y proactividad', N'Proactividad y sentido de pertenencia', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (11, N'Cuéntame sobre una decisión difícil que tuviste que tomar en un proyecto. ¿Cómo llegaste a esa decisión?', N'Toma de decisiones', N'Pensamiento analítico y criterio', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (12, N'Describe una situación donde tuviste que trabajar bajo mucha presión con un deadline muy ajustado. ¿Cómo lo manejaste?', N'Manejo de presión y deadlines', N'Desempeño bajo presión', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (13, N'¿Puedes darme un ejemplo de una vez que identificaste un problema antes de que se convirtiera en algo grave?', N'Iniciativa y proactividad', N'Anticipación de problemas', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (14, N'Háblame de una vez en la que tuviste que adaptarte a un cambio inesperado en un proyecto.', N'Adaptabilidad al cambio', N'Flexibilidad y adaptación', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (15, N'¿Has tenido alguna experiencia liderando un equipo, aunque sea pequeño? Cuéntame cómo fue.', N'Liderazgo', N'Liderazgo y dirección de equipos', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (16, N'Cuéntame sobre una vez en la que tuviste que comunicar malas noticias a tu equipo o a un superior.', N'Comunicación', N'Comunicación asertiva de problemas', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (17, N'Describe una vez en la que tuviste que explicar un concepto técnico complejo a alguien no técnico.', N'Comunicación', N'Traducción técnica para audiencias no técnicas', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (18, N'Cuéntame sobre un logro del que estés particularmente orgulloso en tu carrera o estudios.', N'Iniciativa y proactividad', N'Motivación y autoconocimiento', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (19, N'¿Alguna vez te encontraste en una situación donde no tenías suficiente información para completar una tarea? ¿Qué hiciste?', N'Toma de decisiones', N'Manejo de la ambigüedad', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (20, N'Háblame de una vez en la que cometiste un error significativo en tu código o en un proyecto. ¿Cómo lo resolviste?', N'Manejo del fracaso', N'Responsabilidad y resolución de errores', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (21, N'¿Cómo manejas el feedback negativo de un usuario o cliente sobre algo que construiste?', N'Comunicación', N'Orientación al usuario y empatía', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (22, N'Cuéntame sobre una vez en la que tuviste que defender tu opinión técnica ante alguien con más experiencia.', N'Comunicación', N'Asertividad profesional', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (23, N'Describe una situación donde te asignaron una tarea que considerabas por debajo de tus habilidades. ¿Cómo la manejaste?', N'Adaptabilidad al cambio', N'Actitud profesional y humildad', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (24, N'¿Puedes contarme sobre un momento en el que tuviste que aprender de un fracaso de tu equipo, no solo tuyo?', N'Manejo del fracaso', N'Aprendizaje colectivo del error', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (25, N'Háblame de una situación en la que tuviste que trabajar con alguien que tenía un estilo de trabajo muy diferente al tuyo.', N'Trabajo en equipo', N'Tolerancia y adaptación a diferentes estilos', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (26, N'¿Cómo te mantienes actualizado con las nuevas tecnologías y tendencias en desarrollo de software?', N'Aprendizaje continuo', N'Autodesarrollo profesional continuo', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (27, N'Cuéntame sobre una vez en la que tuviste que decir ''no'' a una solicitud o petición en un contexto profesional o académico.', N'Toma de decisiones', N'Establecimiento de límites profesionales', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (28, N'Describe una situación en la que tuviste que motivar a un compañero que estaba desmotivado o frustrado.', N'Liderazgo', N'Inteligencia emocional y motivación', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (29, N'¿Alguna vez tuviste que abandonar una idea o enfoque en el que habías invertido mucho tiempo? ¿Cómo lo manejaste?', N'Adaptabilidad al cambio', N'Desapego profesional y pragmatismo', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (30, N'Cuéntame sobre una vez en la que propusiste una mejora en el proceso de trabajo de tu equipo.', N'Iniciativa y proactividad', N'Mejora continua de procesos', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (31, N'Describe una situación en la que tuviste que trabajar en un proyecto con requisitos ambiguos o incompletos.', N'Adaptabilidad al cambio', N'Tolerancia a la ambigüedad', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (32, N'¿Has tenido que sacrificar calidad por velocidad o viceversa alguna vez? ¿Cómo tomaste esa decisión?', N'Toma de decisiones', N'Balance calidad-velocidad (trade-offs)', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (33, N'Cuéntame sobre una vez en la que ayudaste a un compañero que estaba bloqueado con un problema técnico.', N'Trabajo en equipo', N'Mentoría y apoyo técnico entre pares', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (34, N'¿Has tenido que cumplir una tarea o proyecto donde los recursos eran muy limitados? ¿Cómo lo resolviste?', N'Manejo de presión y deadlines', N'Ingenio con recursos limitados', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (35, N'Describe un momento en el que tuviste que dar feedback constructivo a un compañero sobre su trabajo.', N'Liderazgo', N'Feedback efectivo y constructivo', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (36, N'¿Alguna vez has tenido que aprender a usar una herramienta o tecnología que no te gustaba? ¿Cómo lo manejaste?', N'Adaptabilidad al cambio', N'Profesionalismo ante preferencias personales', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (37, N'Cuéntame sobre una vez en la que contribuiste a crear un buen ambiente de trabajo en tu equipo.', N'Trabajo en equipo', N'Cultura de equipo positiva', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (38, N'¿Puedes describir una situación en la que tu persistencia hizo la diferencia para resolver un problema?', N'Manejo del fracaso', N'Perseverancia y tenacidad', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (39, N'Háblame de una vez en la que tuviste que equilibrar la vida personal con responsabilidades académicas o profesionales.', N'Gestión del tiempo', N'Balance vida-trabajo y autocuidado', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (40, N'Describe una situación en la que tuviste que trabajar con poca o ninguna supervisión directa.', N'Iniciativa y proactividad', N'Autonomía y autogestión', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (41, N'¿Puedes contarme sobre una ocasión en la que recibiste reconocimiento por tu trabajo? ¿Qué hiciste para merecerlo?', N'Trabajo en equipo', N'Ética de trabajo y mérito', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (42, N'Cuéntame sobre una vez en la que tuviste que cambiar tu enfoque de comunicación para ser efectivo con una audiencia diferente.', N'Comunicación', N'Adaptabilidad comunicativa', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (43, N'Describe una situación en la que no estabas de acuerdo con una decisión de tu superior pero tuviste que ejecutarla.', N'Adaptabilidad al cambio', N'Profesionalismo y compromiso organizacional', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (44, N'¿Alguna vez identificaste una oportunidad de automatizar algo que se hacía manualmente? Cuéntame.', N'Iniciativa y proactividad', N'Mentalidad de automatización y eficiencia', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (45, N'Háblame de una situación en la que tu ética o valores entraron en conflicto con lo que te pedían hacer.', N'Toma de decisiones', N'Integridad y ética profesional', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (46, N'Cuéntame sobre una vez que tuviste que aprender de alguien con menos experiencia o jerarquía que tú.', N'Aprendizaje continuo', N'Humildad intelectual', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (47, N'¿Puedes describir una situación en la que tuviste que manejar expectativas poco realistas de un profesor, jefe o cliente?', N'Manejo de presión y deadlines', N'Gestión de expectativas', N'STAR', N'Senior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (48, N'Describe una vez en la que tuviste que integrar tu trabajo con el de otros equipos o personas externas.', N'Trabajo en equipo', N'Colaboración inter-equipos', N'STAR', N'Mid', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (49, N'Cuéntame sobre una ocasión en la que tuviste que gestionar tu propio estrés durante un periodo particularmente difícil.', N'Gestión del tiempo', N'Autoregulación emocional y manejo del estrés', N'STAR', N'Junior', 1);

    INSERT INTO BehavioralQuestions (Id, QuestionText, Category, Competency, EvaluationMethod, Difficulty, IsActive)
    VALUES (50, N'¿Hay alguna habilidad blanda que consideras que necesitas mejorar? ¿Qué estás haciendo al respecto?', N'Aprendizaje continuo', N'Autoconocimiento y desarrollo personal', N'STAR', N'Junior', 1);

    SET IDENTITY_INSERT BehavioralQuestions OFF;

    -- Criterios de evaluación
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (1, N'Describe una situación específica y real, no genérica ni hipotética', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (1, N'Explica qué hizo personalmente para resolver la situación, no solo qué hizo el equipo', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (1, N'Demuestra empatía y comprensión hacia la perspectiva del compañero', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (1, N'Menciona un resultado concreto y medible de sus acciones', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (1, N'Reflexiona sobre lo que aprendió de la experiencia', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (2, N'Presenta ambas perspectivas técnicas de forma objetiva, sin despreciar la del otro', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (2, N'Describe un proceso de evaluación basado en datos o criterios técnicos, no en opiniones', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (2, N'Muestra disposición a cambiar de opinión si la evidencia lo justifica', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (2, N'El resultado incluye una decisión clara y las razones detrás de ella', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (2, N'Mantiene la relación profesional independientemente del resultado', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (3, N'Describe la crítica específica que recibió, sin minimizarla', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (3, N'Muestra una reacción madura: escucha, procesa, no se pone a la defensiva', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (3, N'Explica las acciones concretas que tomó para mejorar basándose en el feedback', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (3, N'Menciona un resultado positivo derivado de haber aceptado la crítica', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (3, N'Reconoce el valor del feedback como herramienta de crecimiento', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (4, N'Describe el conflicto de forma neutral sin tomar partido explícito', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (4, N'Explica cómo escuchó activamente ambas partes antes de proponer algo', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (4, N'Propone una solución que incorpora elementos de ambas perspectivas', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (4, N'El resultado resuelve el conflicto y preserva la relación entre los involucrados', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (4, N'Demuestra habilidades de liderazgo informal', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (5, N'Define claramente su rol y contribución individual dentro del equipo', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (5, N'Reconoce las contribuciones de los demás miembros, no solo las propias', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (5, N'Describe cómo se coordinó con el equipo: comunicación, herramientas, metodología', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (5, N'El resultado demuestra un impacto tangible de su participación', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (5, N'Muestra disposición para ayudar más allá de sus responsabilidades asignadas', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (6, N'Especifica qué tuvo que aprender y por qué era necesario', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (6, N'Describe su estrategia de aprendizaje: recursos usados, método, organización del tiempo', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (6, N'Muestra proactividad en buscar la información, no esperar a que se la dieran', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (6, N'Demuestra que logró aplicar el conocimiento nuevo de forma efectiva', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (6, N'Reflexiona sobre cómo esta experiencia cambió su forma de aprender', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (7, N'Identifica el nivel de conocimiento previo de la otra persona antes de explicar', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (7, N'Adapta la explicación usando analogías, ejemplos prácticos o visualizaciones', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (7, N'Muestra paciencia y disposición para repetir o cambiar de enfoque si no funciona', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (7, N'Verifica que la otra persona realmente entendió, no solo asiente', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (7, N'El resultado muestra que la persona logró aplicar el conocimiento', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (8, N'Admite honestamente qué salió mal sin buscar excusas externas', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (8, N'Identifica las causas raíz del problema, no solo los síntomas', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (8, N'Describe acciones correctivas que tomó durante o después del fracaso', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (8, N'Extrae lecciones concretas y aplicables para el futuro', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (8, N'Demuestra que cambió su comportamiento basándose en lo aprendido', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (9, N'Describe la carga de trabajo específica: cuántas tareas, qué plazos, qué complejidad', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (9, N'Explica su sistema de organización: herramientas, métodos, criterios de priorización', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (9, N'Muestra capacidad de identificar qué es urgente vs. qué es importante', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (9, N'Demuestra que completó las tareas de forma satisfactoria o que pidió ayuda a tiempo', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (9, N'Reflexiona sobre qué haría diferente con la experiencia actual', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (10, N'Identifica un problema o área de mejora que nadie le pidió que atendiera', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (10, N'Explica por qué decidió actuar en vez de ignorarlo o delegarlo', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (10, N'Describe las acciones específicas que tomó por iniciativa propia', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (10, N'El resultado muestra un impacto positivo en el equipo o proyecto', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (10, N'No invade responsabilidades ajenas ni pasa por encima de otros', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (11, N'Define claramente por qué la decisión era difícil: qué estaba en juego', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (11, N'Describe las opciones que evaluó y los criterios que usó para decidir', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (11, N'Muestra que consultó con otros o buscó información antes de decidir', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (11, N'Asume la responsabilidad de la decisión, sea cual sea el resultado', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (11, N'Explica cómo comunicó la decisión al equipo', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (12, N'Describe la presión real: qué deadline, qué consecuencias si no se cumplía', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (12, N'Explica cómo mantuvo la calma y se organizó bajo presión', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (12, N'Muestra priorización: qué hizo primero y qué dejó para después', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (12, N'El resultado demuestra que cumplió o que manejó las expectativas de forma madura', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (12, N'Reflecciona sobre cómo manejaría la situación de forma diferente ahora', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (13, N'Describe cómo identificó el problema potencial: observación, análisis, intuición técnica', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (13, N'Explica por qué decidió actuar proactivamente en vez de esperar', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (13, N'Detalla las acciones preventivas que tomó', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (13, N'El resultado muestra que su intervención evitó un problema mayor', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (13, N'Comunicó el riesgo al equipo de forma efectiva', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (14, N'Describe el cambio inesperado y su impacto en el proyecto', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (14, N'Muestra una actitud positiva o al menos constructiva ante el cambio', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (14, N'Explica cómo re-planificó o ajustó su trabajo para acomodar el cambio', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (14, N'El resultado muestra que se adaptó exitosamente', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (14, N'No se queda en la queja sino que pasa rápidamente a la acción', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (15, N'Describe su estilo de liderazgo: directivo, colaborativo, delegativo', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (15, N'Explica cómo distribuyó tareas considerando las fortalezas de cada miembro', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (15, N'Muestra que facilitó el trabajo del equipo, no solo dio órdenes', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (15, N'Manejo de situaciones difíciles: miembros que no cumplen, conflictos, retrasos', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (15, N'El resultado refleja el trabajo del equipo, no solo del líder', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (16, N'Explica qué eran las malas noticias y por qué era difícil comunicarlas', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (16, N'Describe cómo preparó la comunicación: momento, lugar, forma', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (16, N'Presenta la noticia junto con una propuesta de solución, no solo el problema', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (16, N'Muestra honestidad y transparencia, sin ocultar información', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (16, N'El resultado muestra que la comunicación fue efectiva y se resolvió la situación', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (17, N'Identifica quién era la audiencia y su nivel de conocimiento técnico', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (17, N'Usa analogías cotidianas o metáforas para simplificar el concepto', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (17, N'Evita jerga técnica innecesaria sin perder la precisión del mensaje', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (17, N'Verifica la comprensión del receptor durante y después de la explicación', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (17, N'La otra persona logró tomar una decisión o entender lo necesario', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (18, N'Describe el logro de forma concreta con resultados medibles', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (18, N'Explica por qué es significativo para él/ella personalmente', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (18, N'Detalla el esfuerzo y las dificultades que tuvo que superar para lograrlo', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (18, N'Muestra humildad: reconoce la ayuda de otros si la hubo', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (18, N'Conecta el logro con sus metas profesionales', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (19, N'Describe la información faltante y por qué era crítica', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (19, N'Muestra iniciativa para buscar la información: preguntar, investigar, prototipar', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (19, N'Toma decisiones razonables con información incompleta cuando es necesario', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (19, N'Comunica las suposiciones que hizo y los riesgos asociados', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (19, N'El resultado valida sus suposiciones o explica cómo ajustó cuando obtuvo más información', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (20, N'Admite el error directamente sin minimizarlo ni buscar excusas', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (20, N'Describe el impacto real del error: qué se rompió, a quién afectó', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (20, N'Explica el proceso de debugging y resolución paso a paso', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (20, N'Implementó medidas preventivas para que no vuelva a ocurrir', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (20, N'Comunicó el error de forma transparente al equipo', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (21, N'Escucha la queja sin ponerse a la defensiva ni tomar el feedback como ataque personal', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (21, N'Busca entender la raíz del problema desde la perspectiva del usuario', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (21, N'Toma acciones concretas para resolver la queja o mejorar el producto', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (21, N'Hace seguimiento para verificar que la solución satisfizo al usuario', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (21, N'Usa el feedback para mejorar procesos futuros', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (22, N'Presenta su argumento con respeto pero con firmeza y datos que lo respalden', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (22, N'Muestra que escuchó la posición de la persona senior antes de responder', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (22, N'Basa su defensa en evidencia técnica, no en opinión personal', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (22, N'Acepta el resultado final, sea a su favor o no, de forma profesional', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (22, N'La interacción no dañó la relación profesional', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (23, N'Acepta la tarea con profesionalismo sin mostrar desprecio', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (23, N'Busca la forma de agregar valor extra más allá de lo solicitado', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (23, N'Entiende que todas las tareas tienen un propósito dentro del proyecto', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (23, N'Completa la tarea con la misma calidad que una tarea ''importante''', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (23, N'No se queja con compañeros ni genera mal ambiente', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (24, N'Describe el fracaso del equipo sin señalar culpables individuales', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (24, N'Participa activamente en el análisis post-mortem o retrospectiva', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (24, N'Identifica causas sistémicas, no solo errores individuales', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (24, N'Propone mejoras de proceso que previenen la recurrencia', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (24, N'Muestra madurez al asumir su parte de responsabilidad dentro del equipo', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (25, N'Describe las diferencias de estilo de trabajo sin juzgar al otro como ''malo''', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (25, N'Muestra esfuerzo por entender y adaptarse al estilo del compañero', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (25, N'Encuentra un punto medio que funcione para ambos', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (25, N'El resultado muestra que la colaboración fue productiva a pesar de las diferencias', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (25, N'Reconoce que la diversidad de estilos puede ser una fortaleza', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (26, N'Menciona fuentes específicas: blogs, newsletters, podcasts, comunidades', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (26, N'Describe una rutina o hábito de aprendizaje, no solo eventos aislados', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (26, N'Da ejemplos concretos de tecnologías que aprendió recientemente y cómo las aplicó', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (26, N'Muestra criterio para filtrar qué vale la pena aprender vs. qué es hype', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (26, N'Comparte lo que aprende con otros (blog, presentaciones, pair programming)', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (27, N'Explica por qué era necesario decir no: limitaciones de tiempo, scope creep, viabilidad', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (27, N'Comunica el no de forma respetuosa y profesional, con razones claras', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (27, N'Ofrece alternativas o compromisos cuando es posible', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (27, N'Mantiene la relación profesional después de decir no', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (27, N'No cede ante presión si la razón para decir no es válida', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (28, N'Identifica las señales de desmotivación y las aborda de forma empática', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (28, N'Escucha activamente antes de ofrecer soluciones o consejos', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (28, N'Sus acciones son genuinas, no manipulativas', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (28, N'Adapta su enfoque al tipo de persona y situación', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (28, N'El resultado muestra una mejora real en la actitud o desempeño del compañero', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (29, N'Reconoce que la idea no funcionaba basándose en evidencia, no en emociones', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (29, N'Toma la decisión de abandonar antes de que sea demasiado tarde (no cae en sunk cost fallacy)', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (29, N'Salva lo que se pueda reutilizar del trabajo invertido', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (29, N'No muestra amargura por el tiempo ''perdido'' sino que lo ve como aprendizaje', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (29, N'Comunica el cambio de dirección al equipo de forma constructiva', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (30, N'Identifica un problema real en el proceso, no un problema inventado', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (30, N'Propone una solución concreta y factible, no solo se queja', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (30, N'Implementa la mejora o lidera su implementación', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (30, N'Mide el impacto de la mejora: ahorro de tiempo, reducción de errores, etc.', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (30, N'Convence al equipo con argumentos, no impone la mejora', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (31, N'No espera a tener todos los requisitos para empezar a trabajar', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (31, N'Hace preguntas inteligentes para clarificar lo más crítico', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (31, N'Toma decisiones razonables con la información disponible y documenta sus suposiciones', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (31, N'Construye de forma iterativa: empieza con lo seguro y ajusta cuando hay más claridad', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (31, N'Comunica proactivamente las decisiones tomadas y los riesgos asumidos', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (32, N'Entiende el contexto: cuándo es aceptable sacrificar calidad y cuándo no', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (32, N'Hace el trade-off de forma consciente y explícita, no por accidente', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (32, N'Comunica el trade-off al equipo/supervisor con los riesgos', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (32, N'Si sacrifica calidad, tiene un plan para remediar la deuda técnica después', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (32, N'Justifica la decisión con criterios de negocio, no solo técnicos', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (33, N'Se ofrece a ayudar voluntariamente, no espera a que le pidan', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (33, N'Enseña el proceso de resolución, no solo da la respuesta', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (33, N'Muestra paciencia y adapta su explicación al nivel del compañero', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (33, N'El compañero queda capacitado para resolver problemas similares solo', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (33, N'Balancea ayudar a otros con completar su propio trabajo', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (34, N'Describe los recursos limitados de forma específica: tiempo, dinero, equipo, herramientas', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (34, N'Muestra creatividad para resolver el problema con lo disponible', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (34, N'Prioriza funcionalidades basándose en el impacto vs. esfuerzo', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (34, N'Utiliza herramientas gratuitas o alternativas de forma inteligente', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (34, N'El resultado es funcional aunque no sea perfecto', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (35, N'Da el feedback en privado, no frente a otros', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (35, N'Se enfoca en el trabajo o comportamiento, no en la persona', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (35, N'Ofrece sugerencias concretas de mejora, no solo critica', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (35, N'Balancea lo positivo con lo que necesita mejorar', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (35, N'El compañero recibe bien el feedback y mejora', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (36, N'Muestra disposición a aprender aunque no sea su preferencia personal', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (36, N'Separa la opinión personal de la necesidad profesional', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (36, N'Describe un esfuerzo genuino de aprendizaje, no solo quejarse', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (36, N'Reconoce los méritos de la herramienta aunque prefiera otra', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (36, N'El resultado muestra que logró ser productivo con la herramienta', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (37, N'Describe acciones concretas, no solo ''ser buena onda''', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (37, N'Las acciones benefician a todo el equipo, no solo a él/ella', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (37, N'Muestra consistencia: no fue un acto aislado sino un patrón de comportamiento', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (37, N'El resultado se refleja en la dinámica del equipo', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (37, N'No busca reconocimiento explícito por sus acciones', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (38, N'Describe un problema que requirió esfuerzo sostenido, no solo un intento', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (38, N'Muestra diferentes enfoques que probó antes de encontrar la solución', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (38, N'No se rinde ante los primeros fracasos pero sabe cuándo pedir ayuda', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (38, N'El resultado justifica la persistencia: el problema realmente se resolvió', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (38, N'Balancea persistencia con pragmatismo — no es terquedad ciega', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (39, N'Reconoce la importancia del balance sin glorificar el burnout', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (39, N'Describe estrategias concretas de organización del tiempo', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (39, N'Establece límites saludables: sabe decir no y delegar', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (39, N'El resultado muestra que cumplió sus responsabilidades sin sacrificar su bienestar', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (39, N'No presenta el overwork como virtud', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (40, N'Demuestra capacidad de organizarse sin que alguien le diga qué hacer', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (40, N'Establece sus propias metas y plazos cuando no se los dan', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (40, N'Busca feedback proactivamente, no espera a que se lo den', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (40, N'Toma decisiones independientes pero sabe cuándo escalar', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (40, N'El resultado muestra que fue productivo sin supervisión constante', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (41, N'El reconocimiento fue por mérito genuino, no por suerte o política', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (41, N'Describe el esfuerzo detrás del logro, no solo el resultado', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (41, N'Comparte el crédito con quienes contribuyeron', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (41, N'Muestra gratitud sin falsa modestia', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (41, N'El logro tuvo un impacto medible en el equipo o proyecto', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (42, N'Identifica que su estilo habitual de comunicación no funciona con esta audiencia', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (42, N'Adapta el nivel técnico, formato y tono del mensaje', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (42, N'Verifica que el mensaje fue recibido correctamente', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (42, N'Muestra flexibilidad para usar diferentes canales o formatos', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (42, N'El resultado demuestra comunicación efectiva con la nueva audiencia', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (43, N'Expresa su desacuerdo de forma respetuosa y con argumentos antes de la decisión', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (43, N'Una vez tomada la decisión, la ejecuta con profesionalismo y calidad', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (43, N'No sabotea ni se queja con el equipo después de la decisión', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (43, N'Entiende que no siempre tendrá la razón y acepta la jerarquía', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (43, N'Si la decisión resulta mal, no dice ''te lo dije''', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (44, N'Identifica un proceso manual repetitivo que consume tiempo del equipo', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (44, N'Propone y desarrolla una solución de automatización factible', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (44, N'Cuantifica el ahorro de tiempo o reducción de errores', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (44, N'La automatización es mantenible y documentada', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (44, N'Capacita al equipo para usar la automatización', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (45, N'Identifica claramente el conflicto ético sin exagerar', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (45, N'Actúa con integridad manteniendo sus valores de forma profesional', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (45, N'Busca una solución que sea ética Y funcional', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (45, N'Comunica su posición con respeto, sin moralizar', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (45, N'Acepta las consecuencias de su decisión ética', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (46, N'Reconoce que el conocimiento no depende de la jerarquía o experiencia', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (46, N'Muestra genuina apertura a aprender de quien sea', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (46, N'Describe qué aprendió y cómo lo aplicó', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (46, N'No muestra incomodidad o vergüenza por aprender de alguien ''menor''', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (46, N'Reconoce públicamente la contribución de esa persona', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (47, N'Identifica las expectativas poco realistas con datos, no con opiniones', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (47, N'Comunica las limitaciones de forma profesional y propositiva', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (47, N'Propone alternativas factibles que satisfagan las necesidades reales', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (47, N'No simplemente dice ''no se puede'' — ofrece qué SÍ se puede hacer', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (47, N'Negocia un alcance realista que ambas partes acepten', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (48, N'Describe los desafíos de coordinación entre equipos diferentes', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (48, N'Muestra habilidad para comunicarse con personas de contextos técnicos diferentes', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (48, N'Establece acuerdos claros: interfaces, formatos, plazos', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (48, N'Resuelve problemas de integración de forma proactiva', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (48, N'El resultado muestra una integración exitosa', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (49, N'Reconoce el estrés como algo normal sin pretender que es inmune', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (49, N'Describe estrategias específicas de manejo del estrés, no solo ''aguantar''', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (49, N'Las estrategias son saludables, no destructivas (no recurre a alcohol, aislamiento, etc.)', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (49, N'Mantiene su rendimiento a un nivel aceptable a pesar del estrés', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (49, N'Pide ayuda cuando lo necesita sin verlo como debilidad', 1, 4);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (50, N'Identifica una debilidad real y específica, no una disfrazada de fortaleza', 1, 0);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (50, N'Muestra autoconciencia honesta sin ser autodestructivo', 1, 1);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (50, N'Describe acciones concretas que está tomando para mejorar', 1, 2);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (50, N'Mide su progreso de alguna forma', 1, 3);
    INSERT INTO EvaluationCriteria (BehavioralQuestionId, CriteriaText, Weight, OrderIndex) VALUES (50, N'La debilidad es relevante para el contexto profesional', 1, 4);

    -- Red flags
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (1, N'Solo culpa al otro sin reconocer su parte en el conflicto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (1, N'Respuesta vaga como ''siempre trato de llevarme bien con todos''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (1, N'No menciona ninguna acción concreta que haya tomado');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (1, N'Dice que nunca ha tenido problemas con compañeros (falta de autocrítica)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (2, N'Insiste en que su solución era la correcta sin considerar alternativas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (2, N'Resuelve el conflicto apelando a autoridad (''le pregunté al profesor y me dio la razón'')');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (2, N'No menciona criterios técnicos para la decisión');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (2, N'Muestra desprecio por la idea del compañero');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (3, N'Se justifica excesivamente o niega la validez de la crítica');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (3, N'Dice que la crítica fue injusta sin explicar por qué');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (3, N'No menciona ningún cambio de comportamiento después del feedback');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (3, N'Muestra resentimiento hacia quien dio la retroalimentación');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (4, N'Tomó partido inmediatamente por uno de los dos');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (4, N'Escaló el problema a un superior sin intentar resolverlo primero');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (4, N'La resolución ignora completamente la postura de una de las partes');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (4, N'No describe acciones propias, solo narra lo que pasó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (5, N'Se atribuye todo el mérito sin mencionar al equipo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (5, N'No puede explicar qué hicieron los demás miembros');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (5, N'Describe contribuciones vagas como ''ayudé en lo que se necesitaba''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (5, N'El proyecto falló y no reflexiona sobre qué pudo hacer diferente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (6, N'Dice que ''simplemente lo googué'' sin describir un proceso estructurado');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (6, N'No menciona dificultades ni cómo las superó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (6, N'El aprendizaje fue superficial y no lo aplicó realmente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (6, N'Culpa al equipo o al profesor por no haberle enseñado antes');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (7, N'Usa jerga técnica excesiva sin adaptarse al nivel del oyente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (7, N'Muestra frustración o impaciencia con la persona que está aprendiendo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (7, N'Solo le dio un link o documentación sin explicación personal');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (7, N'No verificó si realmente entendió');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (8, N'Culpa completamente a factores externos (equipo, profesor, requisitos)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (8, N'Minimiza el fracaso diciendo que ''no fue tan grave''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (8, N'No identifica ninguna lección aprendida');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (8, N'Describe el mismo error ocurriendo múltiples veces sin corrección');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (9, N'Dice que ''simplemente trabajó más horas'' sin estrategia de organización');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (9, N'No prioriza: intenta hacer todo al mismo tiempo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (9, N'No menciona ninguna herramienta o método concreto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (9, N'El resultado es que falló en todo por no saber priorizar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (10, N'La ''iniciativa'' fue algo que le pidieron hacer y lo presenta como propio');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (10, N'Actuó sin consultar a nadie y causó problemas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (10, N'No puede explicar el impacto de su acción');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (10, N'La historia suena inventada o exagerada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (11, N'Tomó la decisión impulsivamente sin evaluar opciones');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (11, N'Delegó la decisión a alguien más para evitar la responsabilidad');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (11, N'No puede articular los criterios que usó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (11, N'La ''decisión difícil'' no era realmente difícil');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (12, N'Glorifica el crunch o las noches sin dormir como algo positivo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (12, N'No muestra ninguna estrategia, solo ''trabajé más duro''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (12, N'Culpa a otros por el deadline ajustado');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (12, N'La presión fue auto-infligida por procrastinación y no lo reconoce');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (13, N'El problema era obvio y cualquiera lo habría notado');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (13, N'Identificó el problema pero no hizo nada al respecto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (13, N'Se atribuye la prevención de una catástrofe de forma exagerada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (13, N'No puede explicar cómo lo detectó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (14, N'Se queja extensamente del cambio sin hablar de cómo se adaptó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (14, N'Muestra resistencia total al cambio sin intentar adaptarse');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (14, N'No re-planifica, simplemente ignora el cambio');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (14, N'Dice que nunca le ha pasado algo así');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (15, N'Liderazgo autoritario: ''yo decidía todo y los demás ejecutaban''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (15, N'No distribuyó tareas, hizo todo él mismo porque ''nadie más podía''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (15, N'No menciona cómo manejó cuando alguien no cumplía');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (15, N'Confunde liderar con mandar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (16, N'Ocultó el problema esperando que se resolviera solo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (16, N'Comunicó las malas noticias culpando a otros');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (16, N'No propuso ninguna solución junto con el problema');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (16, N'Esperó demasiado tiempo para comunicar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (17, N'Usa la misma jerga técnica que con un desarrollador');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (17, N'Se frustra o muestra condescendencia hacia la persona no técnica');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (17, N'La explicación es correcta pero incomprensible para el receptor');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (17, N'No adapta el nivel de detalle a la necesidad real');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (18, N'El logro es trivial y no requirió esfuerzo significativo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (18, N'No puede explicar por qué es importante para él/ella');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (18, N'Se centra solo en el resultado sin mencionar el proceso');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (18, N'Exagera el logro de forma evidente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (19, N'Se paralizó y no hizo nada hasta tener toda la información');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (19, N'Asumió cosas sin comunicar sus suposiciones a nadie');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (19, N'No intentó buscar la información que faltaba');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (19, N'Tomó decisiones importantes sin ningún análisis');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (20, N'Dice que nunca ha cometido errores significativos');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (20, N'Culpa a herramientas, documentación o compañeros');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (20, N'Resolvió el error pero no implementó prevención');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (20, N'No comunicó el error a nadie');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (21, N'Desestima el feedback diciendo que ''el usuario no sabe usarlo''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (21, N'Se pone a la defensiva y justifica cada decisión de diseño');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (21, N'No toma ninguna acción después de recibir el feedback');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (21, N'Toma el feedback como ataque personal y se desmotiva');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (22, N'Cedió inmediatamente sin presentar su argumento por temor');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (22, N'Fue agresivo o irrespetuoso con la persona senior');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (22, N'No tenía argumentos técnicos sólidos, solo ''intuición''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (22, N'Guardó rencor después de que no le dieron la razón');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (23, N'Se quejó abiertamente de que la tarea era ''muy fácil para él''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (23, N'Hizo la tarea con desgano o baja calidad');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (23, N'Pidió que se la asignaran a alguien ''menos calificado''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (23, N'Muestra arrogancia al describir la situación');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (24, N'Señala a un miembro específico como el culpable del fracaso');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (24, N'Se desliga del fracaso diciendo que su parte sí funcionó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (24, N'No participa en el análisis ni propone mejoras');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (24, N'No extrae ninguna lección del fracaso');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (25, N'Insiste en que su estilo de trabajo es el único correcto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (25, N'No hace ningún esfuerzo por adaptarse');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (25, N'Describe al compañero de forma despectiva');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (25, N'La historia termina con que trabajaron por separado sin realmente colaborar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (26, N'Dice ''solo aprendo lo que necesito para la clase o el trabajo''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (26, N'No puede nombrar ninguna tecnología nueva que haya explorado recientemente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (26, N'Aprende de forma pasiva (solo ve videos) sin aplicar nada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (26, N'Sigue todas las modas sin criterio');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (27, N'Nunca dice no y asume toda la carga (no sabe poner límites)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (27, N'Dice no de forma brusca o sin explicación');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (27, N'Dice no por pereza, no por razones legítimas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (27, N'No ofrece ninguna alternativa');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (28, N'Ignora la desmotivación del compañero');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (28, N'Da consejos genéricos tipo ''échale ganas'' sin entender el problema');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (28, N'Reporta la desmotivación al profesor/jefe en vez de intentar ayudar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (28, N'Su ''motivación'' es realmente presión disfrazada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (29, N'Se aferró a la idea demasiado tiempo por orgullo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (29, N'Abandonó sin intentar ajustar o pivotar primero');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (29, N'Culpa a otros por haber apoyado la idea originalmente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (29, N'No aprendió nada de la experiencia');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (30, N'La mejora es obvia y cualquiera la habría propuesto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (30, N'Propuso la mejora pero no la implementó');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (30, N'No puede cuantificar el impacto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (30, N'Impuso el cambio sin consenso del equipo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (31, N'Se paraliza hasta que alguien le dé requisitos perfectos');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (31, N'No hace preguntas y asume todo por su cuenta');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (31, N'Se queja de los requisitos incompletos sin proponer cómo avanzar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (31, N'Construye una solución completa basada en suposiciones sin validar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (32, N'Siempre sacrifica calidad sin plan de remediación');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (32, N'Siempre prioriza calidad perfecta sin considerar el contexto de negocio');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (32, N'No comunica el trade-off a nadie');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (32, N'No distingue entre deuda técnica intencional y negligencia');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (33, N'Le resuelve el problema sin enseñarle nada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (33, N'Muestra superioridad o condescendencia al ayudar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (33, N'Ayuda pero se queja de perder su tiempo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (33, N'No verifica que el compañero haya entendido');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (34, N'Se rinde porque no tiene los recursos ''ideales''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (34, N'No intenta buscar alternativas creativas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (34, N'Gasta presupuesto en herramientas premium sin justificación');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (34, N'No prioriza: intenta hacer todo con recursos limitados y no termina nada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (35, N'Da el feedback frente a todo el equipo avergonzando al compañero');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (35, N'Solo critica sin ofrecer soluciones o ejemplos de mejora');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (35, N'Evita dar feedback por temor a conflictos');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (35, N'El feedback es vago: ''necesitas mejorar tu código''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (36, N'Se negó rotundamente a usar la herramienta');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (36, N'La usó pero con actitud negativa constante que afectó al equipo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (36, N'No hizo ningún esfuerzo real de aprendizaje');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (36, N'Saboteó el proyecto para demostrar que la herramienta era mala');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (37, N'Sus ''contribuciones'' son genéricas: ''siempre soy amable''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (37, N'Confunde socializar con contribuir al ambiente de trabajo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (37, N'No puede dar un ejemplo concreto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (37, N'Sus acciones son para quedar bien, no genuinas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (38, N'La persistencia fue realmente terquedad: siguió el mismo enfoque fallido repetidamente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (38, N'No pidió ayuda cuando debió haberlo hecho');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (38, N'El problema era trivial y no requería persistencia');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (38, N'Se rindió al final y alguien más lo resolvió');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (39, N'Glorifica trabajar sin descanso como señal de compromiso');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (39, N'No tiene estrategias: simplemente ''se esfuerza más''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (39, N'Sacrifica siempre lo personal sin cuestionarlo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (39, N'No reconoce la importancia del descanso');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (40, N'Se paraliza sin supervisión y no produce nada');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (40, N'Toma todas las decisiones solo sin consultar nunca');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (40, N'No reporta avances ni pide feedback');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (40, N'Confunde autonomía con aislamiento');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (41, N'Se atribuye méritos que fueron del equipo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (41, N'El reconocimiento fue por algo trivial');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (41, N'No puede explicar qué hizo específicamente para merecerlo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (41, N'Muestra excesiva arrogancia al hablar del reconocimiento');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (42, N'Usa el mismo estilo de comunicación con todos sin adaptar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (42, N'No detecta que su mensaje no está llegando');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (42, N'Culpa a la audiencia por no entender en vez de adaptarse');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (42, N'Solo se comunica de forma escrita o solo verbal sin variar');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (43, N'Ejecuta con desgano evidente para demostrar que tenía razón');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (43, N'Se queja con compañeros y genera mal ambiente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (43, N'Sabotea sutilmente la decisión para que falle');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (43, N'No expresó su desacuerdo cuando tuvo la oportunidad y solo guardó resentimiento');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (44, N'Automatiza algo que no valía la pena automatizar (el esfuerzo supera el beneficio)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (44, N'La automatización es frágil y se rompe constantemente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (44, N'Solo él puede mantener la automatización (no está documentada)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (44, N'No puede cuantificar el beneficio');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (45, N'Cede en sus valores sin cuestionarlo');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (45, N'Se convierte en moralista y juzga a los demás');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (45, N'Inventa una situación ética para sonar bien');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (45, N'No hizo nada al respecto y solo se quejó internamente');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (46, N'Muestra incomodidad por haber aprendido de alguien con menos experiencia');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (46, N'No reconoce que aprendió algo, minimiza la contribución del otro');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (46, N'Nunca ha aprendido de alguien con menos experiencia (falta de humildad)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (46, N'Dice que aprende de todos pero no da un ejemplo concreto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (47, N'Acepta las expectativas irrealistas sin cuestionar y después falla');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (47, N'Solo dice que no se puede sin ofrecer alternativas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (47, N'Es confrontativo o irrespetuoso al manejar las expectativas');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (47, N'No presenta datos que respalden por qué es poco realista');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (48, N'Culpa al otro equipo por todos los problemas de integración');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (48, N'No se comunicó con el otro equipo hasta el último momento');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (48, N'No estableció contratos o interfaces claras');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (48, N'Trabajó en aislamiento y esperó que ''mágicamente'' todo se integrara');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (49, N'Dice que nunca se estresa (falta de autoconciencia)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (49, N'Glorifica el sufrimiento como señal de compromiso');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (49, N'Sus estrategias de manejo son aislarse o ''simplemente aguantar''');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (49, N'El estrés lo llevó al burnout y no aprendió nada de la experiencia');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (50, N'Dice ''soy demasiado perfeccionista'' u otra debilidad disfrazada de fortaleza');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (50, N'No identifica ninguna área de mejora (falta de autoconocimiento)');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (50, N'Identifica la debilidad pero no está haciendo nada al respecto');
    INSERT INTO RedFlags (BehavioralQuestionId, FlagText) VALUES (50, N'La debilidad no tiene nada que ver con el contexto profesional');

    -- Respuestas ejemplo
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (1, N'En un proyecto de la universidad, un compañero no entregaba sus partes del código a tiempo y no respondía los mensajes del grupo. En vez de quejarme con el profesor, decidí hablar con él directamente. Descubrí que estaba lidiando con problemas familiares y no sabía cómo pedir ayuda. Propuse redistribuir temporalmente sus tareas más pesadas entre el resto del equipo, y le asigné partes más pequeñas que pudiera manejar. Al final entregamos el proyecto a tiempo con calificación de 9, y él me agradeció por no haberlo expuesto. Aprendí que antes de juzgar a alguien, es mejor preguntar qué está pasando.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (2, N'En mi proyecto de base de datos, mi compañero quería usar MongoDB y yo PostgreSQL. En vez de discutir basados en preferencias, propuse que hiciéramos una tabla comparativa con los requisitos del proyecto: teníamos relaciones complejas entre entidades, necesitábamos transacciones ACID y el profesor pedía normalización. Con esos criterios, PostgreSQL cubría mejor los requisitos. Mi compañero estuvo de acuerdo cuando vio la comparación objetiva. Al final, le enseñé SQL y él me enseñó sobre modelado de documentos. Aprendí que los desacuerdos técnicos se resuelven con datos, no con opiniones.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (3, N'En mi primer code review en las prácticas profesionales, mi supervisor me señaló que mi código no seguía las convenciones del equipo: nombres de variables en español, funciones de 80+ líneas sin separar responsabilidades, y cero comentarios. Al principio me sentí mal, pero entendí que era constructivo. Esa semana estudié las guías de estilo del equipo, refactoricé todo mi código, y empecé a hacer auto-reviews antes de subir mis PRs. Un mes después, mi supervisor usó uno de mis PRs como ejemplo de buen código para los nuevos practicantes.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (4, N'En un proyecto final, dos compañeros discutían fuertemente: uno quería usar React y el otro Angular para el frontend. La discusión se estaba volviendo personal. Les pedí a ambos que escribieran en 10 minutos los 3 principales argumentos técnicos de su elección, sin mencionar preferencias personales. Después comparamos: React tenía más recursos para aprender rápido, pero Angular tenía estructura más clara para nuestro proyecto. Propuse usar React pero adoptando la estructura modular que el otro valoraba de Angular. Ambos aceptaron y terminamos el proyecto exitosamente. Aprendí que separar los argumentos técnicos de los emocionales resuelve discusiones.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (5, N'En el proyecto de ingeniería de software, me ofrecí para diseñar la arquitectura de la API REST porque era mi fortaleza. Además, creé un documento de Notion con los endpoints, modelos y convenciones de código para que todos trabajáramos de forma consistente. Cuando un compañero tuvo problemas con Entity Framework, dediqué una tarde a hacer pair programming con él hasta que entendió las relaciones. Al final, el profesor destacó la consistencia de nuestro código. Mi contribución fue la estructura técnica, pero el éxito fue del equipo porque cada uno dominó su parte.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (6, N'En mi proyecto de redes, el profesor pidió implementar un chat con WebSockets y yo nunca había usado esa tecnología. Tenía dos semanas. Mi plan fue: los primeros 3 días leí la documentación oficial y vi un curso corto en YouTube. Los días 4-7 hice un prototipo básico de chat siguiendo un tutorial. Los días 8-14 lo adapté a nuestro proyecto, agregando salas y mensajes privados. El recurso que más me ayudó fue la documentación de Microsoft SignalR porque tenía ejemplos en C#. Entregamos a tiempo y ahora WebSockets es una de mis tecnologías más fuertes.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (7, N'Mi compañera de equipo no entendía cómo funcionaban los JOINs en SQL. En vez de repetir la definición del libro, usé una analogía: le dije que pensara en dos listas de Excel — una de alumnos y otra de materias — y que un JOIN era como combinarlas por el número de matrícula que ambas compartían. Después le dibujé diagramas de Venn para INNER, LEFT y RIGHT JOIN. Hicimos juntos 5 queries de práctica con datos inventados. Al final de la sesión, ella pudo escribir una query con 3 JOINs para el proyecto. Una semana después me contó que le explicó JOINs a otro compañero usando las mismas analogías.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (8, N'En mi proyecto de tercer semestre, decidimos usar una tecnología nueva que nadie dominaba porque sonaba impresionante. A mitad del semestre nos dimos cuenta de que no podíamos resolver problemas básicos y nos estábamos atrasando. Tuve que proponer al equipo que migráramos a una tecnología que sí conocíamos, lo cual significó rehacer dos semanas de trabajo. Entregamos, pero con una calificación de 7 en vez del 10 que esperábamos. La lección fue clara: elegir tecnología debe basarse en los requisitos y las habilidades del equipo, no en lo que suena más cool. Desde entonces, en cada proyecto hago una evaluación técnica antes de elegir el stack.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (9, N'En sexto semestre tenía 3 proyectos finales con entregas en la misma semana, además de mi servicio social. Hice una lista de todas las entregas con sus fechas y las dividí en tareas pequeñas. Usé Notion para trackear el progreso y asigné bloques de tiempo específicos a cada proyecto. Identifiqué que el proyecto de redes era el más pesado, así que lo empecé primero. Para los otros dos, coordiné con mis equipos para repartirnos mejor las tareas. Entregué los tres a tiempo: dos con 9 y uno con 10. Aprendí que la clave no es trabajar más horas, sino planificar desde el inicio.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (10, N'En mis prácticas profesionales noté que el equipo no tenía documentación del API. Cada vez que alguien nuevo entraba, tardaba días en entender los endpoints. Sin que nadie me lo pidiera, durante mis tiempos muertos empecé a documentar los endpoints en Swagger y creé un README con instrucciones de setup del proyecto. Cuando llegó el siguiente practicante, pudo levantar el proyecto en 2 horas en vez de los 2 días que me tomó a mí. Mi supervisor adoptó la práctica y ahora todos documentan sus endpoints antes del merge.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (11, N'A mitad de nuestro proyecto de ingeniería de software, descubrimos que la librería de autenticación que estábamos usando tenía una vulnerabilidad conocida. Teníamos dos opciones: parchearla manualmente (más rápido pero riesgoso) o migrar a otra librería (más seguro pero costaba una semana). Investigué la vulnerabilidad, consulté con el equipo y con un amigo que trabaja en seguridad. Decidí migrar porque la vulnerabilidad permitía SQL injection, y aunque perdimos una semana, la decisión era la correcta técnicamente. Le expliqué al equipo que la seguridad no es negociable. Entregamos con un día de retraso pero con el código seguro.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (12, N'En mi trabajo de prácticas, un viernes a las 4 PM nos dijeron que el demo para el cliente se adelantó al lunes. Nos faltaban 3 funcionalidades. En vez de entrar en pánico, hice una lista de las 3 features y evalué cuáles eran visibles en el demo y cuáles podíamos simular. Prioricé las dos que el cliente iba a usar directamente, y la tercera la dejé con datos hardcodeados para la demo. Trabajé sábado medio día, no el fin de semana completo. El lunes el demo salió bien y nadie notó que la tercera feature no estaba conectada al backend. Aprendí que bajo presión, lo importante es identificar qué realmente importa.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (13, N'En un proyecto de equipo, noté que estábamos todos trabajando en la misma rama de Git sin hacer branches. Con 4 personas committeando directamente a main, era cuestión de tiempo que alguien sobrescribiera el trabajo de otro. Antes de que pasara, propuse al equipo adoptar Git Flow: cada quien en su branch, con pull requests para merge. Algunos no sabían usar branches, así que hice una sesión de 30 minutos explicándolo. Dos semanas después, cuando dos compañeros modificaron el mismo archivo, el merge conflict se resolvió fácil gracias a los branches separados. Sin esa prevención, habríamos perdido código.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (14, N'A mitad de mi proyecto de bases de datos, el profesor cambió los requisitos: en vez de una aplicación de escritorio, ahora quería una aplicación web. Teníamos 3 semanas para la entrega. En vez de quejarme, evalué qué podíamos reutilizar: toda la lógica de negocio y la base de datos seguían siendo válidas, solo necesitábamos cambiar la capa de presentación. Propuse usar Blazor porque ya teníamos todo en C# y no necesitábamos aprender un framework de JavaScript nuevo. Trabajamos dos semanas intensas, pero entregamos a tiempo. El profesor quedó impresionado con nuestra capacidad de adaptación y nos dio puntos extra.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (15, N'En el proyecto final de ingeniería de software, me eligieron como líder del equipo de 5 personas. Lo primero que hice fue reunirme con cada uno para conocer sus fortalezas: uno era bueno en frontend, otro en bases de datos, otro en documentación. Asigné tareas basándome en eso, no arbitrariamente. Establecimos daily standups de 10 minutos por WhatsApp donde cada quien reportaba avance y bloqueos. Cuando un compañero se atrasó con el módulo de autenticación, no lo regañé — me senté con él a hacer pair programming y resolvimos juntos. Entregamos con 9.5 y el profesor destacó nuestra organización. Aprendí que liderar es servir al equipo, no controlarlo.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (16, N'En mis prácticas, me di cuenta de que un módulo que yo desarrollé tenía un bug que podía causar duplicados en la base de datos de producción. En vez de intentar arreglarlo en silencio, fui con mi supervisor al día siguiente y le expliqué: ''Encontré un bug en mi módulo de registros, puede causar duplicados. Ya identifiqué la causa y tengo un fix listo que necesita tu review antes de subirlo. También preparé un script para limpiar los duplicados que ya se generaron''. Mi supervisor agradeció la transparencia y me dijo que lo peor hubiera sido enterarse por un reporte de error del cliente. El fix se aplicó ese mismo día.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (17, N'Mi mamá me preguntó por qué su página de internet era lenta. En vez de hablar de DNS, caché y CDN, le expliqué así: ''Imagina que cada vez que quieres ver una página, tu computadora tiene que llamar por teléfono a otra computadora que está en otro país para pedirle la información. Si la línea está ocupada o el otro país está lejos, tarda más. Lo que podemos hacer es guardar una copia de las páginas que visitas seguido en tu computadora, para que no tenga que llamar cada vez''. Entendió perfectamente y le limpié el caché del navegador. Usé la misma analogía en una presentación del proyecto para explicar caching al profesor de administración.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (18, N'Publicar mi primera app en Google Play durante quinto semestre. Era una app de cifrado para mi grupo scout que implementaba 11 algoritmos de cifrado. Lo que me enorgullece no es la app en sí, sino que aprendí .NET MAUI desde cero, implementé el patrón Strategy para los algoritmos, configuré CI con GitHub Actions, y resolví un problema complejo de OCR con la cámara para reconocer símbolos cifrados. Tardé 3 meses de trabajo extra fuera de clases. Cuando la publiqué y vi que la descargaron 50 personas de mi grupo scout, sentí que por primera vez mi código tenía usuarios reales, no solo calificación.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (19, N'En mis prácticas me asignaron integrar una API externa, pero la documentación estaba incompleta: faltaban los códigos de error y los límites de rate. Primero intenté contactar al proveedor pero tardaban en responder. Mientras tanto, escribí un cliente que logueaba todas las respuestas de la API, incluyendo headers. Después de unos días de pruebas, documenté los códigos de error que fui descubriendo y los rate limits reales. Compartí mi documentación no-oficial con el equipo y resultó más útil que la oficial. Cuando el proveedor finalmente respondió, confirmó lo que ya habíamos descubierto.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (20, N'En mi proyecto de prácticas, hice un DELETE en SQL Server sin WHERE en la tabla de configuraciones de producción. Se borraron 200 registros. Cuando me di cuenta, lo primero que hice fue avisar a mi supervisor inmediatamente, no intentar arreglarlo solo. Afortunadamente teníamos backups diarios y restauramos la tabla en 30 minutos. Después de eso, implementé tres cambios: empecé a usar transacciones con BEGIN TRAN para queries destructivos, creé un ambiente de staging para probar queries peligrosos, y propuse al equipo una política de ''cuatro ojos'' para queries en producción. Nunca más me pasó algo similar.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (21, N'En mis prácticas, un usuario interno reportó que el módulo de reportes que yo hice era ''confuso e inútil''. Mi primera reacción fue sentirme mal, pero en vez de defenderme le pedí que me mostrara exactamente qué le costaba trabajo. Resultó que los filtros no eran intuitivos y los datos se mostraban en un orden que no tenía sentido para su flujo de trabajo. Reorganicé la interfaz basándome en cómo él realmente usaba los reportes, no como yo imaginaba que los usaba. Una semana después me dijo que ahora le ahorraba 30 minutos diarios. Aprendí que el feedback del usuario, aunque duela, es el más valioso.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (22, N'Mi supervisor en las prácticas quería usar almacenamiento en archivos planos para guardar configuraciones del sistema. Yo creía que era mejor usar una tabla en la base de datos que ya teníamos. Preparé un comparativo: con archivos planos tendríamos problemas de concurrencia cuando múltiples instancias leyeran el archivo, no podríamos hacer queries de auditoría, y los deployments serían más complicados. Se lo presenté con respeto: ''Entiendo tu punto sobre la simplicidad, pero ¿podemos revisar estos escenarios?''. Mi supervisor reconoció los puntos de concurrencia y aceptó la base de datos. Me agradeció por haberlo cuestionado con datos en vez de solo aceptar.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (23, N'En mis prácticas me pidieron documentar endpoints que ya existían. No era la tarea más emocionante, pero la tomé como oportunidad: además de documentarlos en Swagger, agregué ejemplos de request/response para cada endpoint, identifiqué 3 endpoints que estaban deprecados y lo reporté, y creé un Postman collection para que el equipo pudiera probar la API fácilmente. Mi supervisor no esperaba tanto y la documentación se convirtió en el estándar del equipo. Aprendí que no hay tareas pequeñas, hay personas que hacen las tareas pequeñas de forma excepcional.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (24, N'En un proyecto de séptimo semestre, nuestro equipo reprobó la primera entrega parcial. El profesor señaló que el código no compilaba, faltaba documentación, y la base de datos no tenía datos de prueba. En vez de buscar culpables, propuse una retrospectiva: descubrimos que nadie había probado la integración completa antes de entregar porque cada quien solo probaba su módulo. Implementamos tres cambios: un branch ''develop'' donde integrábamos cada semana, un checklist de entrega, y un ''integration day'' el jueves antes de cada entrega. Las siguientes tres entregas fueron con calificación de 9 o más.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (25, N'En un proyecto de equipo, mi compañero era muy metódico: quería planificar todo antes de escribir una línea de código. Yo soy más de prototipar rápido y ajustar sobre la marcha. Al inicio chocamos porque él sentía que yo iba muy rápido sin pensar, y yo sentía que él planificaba demasiado. Propuse un compromiso: dedicábamos un día a planificar la arquitectura general como él quería, y después yo prototipaba rápido los módulos individuales. Resultó ser la mejor combinación: su planificación evitó que yo hiciera retrabajos, y mi velocidad de prototipado nos dio tiempo para iterar. Aprendí que los estilos diferentes se complementan.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (26, N'Tengo una rutina semanal: los lunes leo el newsletter de Dev.to y los artículos trending de Hacker News. Los miércoles veo al menos un video técnico en YouTube durante mi comida. Y los fines de semana dedico 2-3 horas a un proyecto personal donde pruebo tecnologías nuevas. Por ejemplo, el mes pasado aprendí sobre Docker Compose porque lo necesitaba para un proyecto, y esta semana estoy explorando cómo funciona RAG con embeddings. No aprendo todo — filtro por lo que es relevante para mi carrera en backend .NET. También comparto lo que aprendo en mi grupo de estudio de la escuela.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (27, N'En el proyecto final, a una semana de la entrega, un compañero quiso agregar una funcionalidad nueva que no estaba en los requisitos: notificaciones push. Le dije: ''Entiendo que sería genial tenerlo, pero a una semana de la entrega es arriesgado. Si lo implementamos mal, puede romper funcionalidades que ya están estables. ¿Qué te parece si lo dejamos como mejora futura y lo documentamos en la sección de trabajo futuro? Así el profesor ve que lo pensamos pero que priorizamos la estabilidad''. Aceptó y el profesor efectivamente valoró que identificáramos mejoras futuras sin arriesgar la entrega.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (28, N'En un proyecto de equipo, noté que un compañero dejó de participar en las reuniones y sus commits se redujeron a casi cero. En vez de presionarlo o reportarlo, lo invité a tomar un café. Me contó que sentía que no entendía nada del proyecto y que su código solo causaba bugs. Le mostré el historial de git: sus primeros commits tenían errores, pero los últimos ya estaban mucho mejor. Le propuse que trabajáramos juntos en pair programming dos tardes por semana. En tres semanas pasó de sentirse inútil a implementar el módulo de reportes completo. A veces las personas no necesitan presión, necesitan que alguien les muestre que sí pueden.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (29, N'Para mi proyecto de TT, inicialmente diseñé un módulo de scraping que extraía preguntas Q&A estructuradas de los sitios web. Después de dos semanas de trabajo, me di cuenta de que la mayoría de sitios no tienen esa estructura limpia — el contenido era artículos largos con preguntas mezcladas en el texto. En vez de forzar mi enfoque original, pivoté a un modelo RAG: en vez de extraer preguntas limpias, extraigo el contenido completo, lo chunkeo, y dejo que el LLM genere las preguntas basándose en el corpus. Reutilicé el 70% de mi código de scraping y el resultado fue mucho más robusto. Aprendí que enamorarse de una solución es peligroso.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (30, N'En mi equipo de prácticas, los code reviews tardaban 3-4 días porque no había un proceso claro. Nadie sabía cuándo revisar ni qué buscar. Propuse tres cosas: un checklist de review con 10 puntos clave (naming, error handling, tests, etc.), una regla de que los PRs se revisaran dentro de 24 horas, y un bot de Slack que notificara cuando un PR llevaba más de un día sin review. Lo presenté en la reunión semanal con datos: ''En el último mes, los PRs tardaron en promedio 3.2 días. Con esto podríamos bajarlo a menos de 1 día''. El equipo aceptó y en un mes los reviews bajaron a 18 horas promedio.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (31, N'En mis prácticas, me pidieron ''hacer un dashboard de métricas para el equipo''. No me dijeron qué métricas, qué datos, ni qué visualizaciones. En vez de esperar más detalles, hice tres cosas: primero, pregunté a tres personas del equipo qué información consultaban con más frecuencia. Segundo, revisé qué datos teníamos disponibles en la base de datos. Tercero, construí un prototipo con las 5 métricas más mencionadas y lo presenté al equipo como borrador. El feedback fue inmediato: ''esto sí pero esto no, y agrégale esto otro''. En dos iteraciones más tuve el dashboard final. Aprendí que un prototipo rápido vale más que semanas esperando requisitos perfectos.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (32, N'Para un demo con un cliente importante, necesitábamos mostrar una feature de búsqueda en 3 días. Hacer una búsqueda con Elasticsearch tardaría una semana. Decidí implementar una búsqueda simple con LIKE en SQL Server que no escalaba pero funcionaba para los 100 registros del demo. Documenté en un issue de Azure DevOps: ''TODO: Migrar búsqueda a Elasticsearch antes de release a producción'' con los criterios de aceptación. Se lo comuniqué a mi supervisor: ''Esto funciona para el demo, pero para producción necesitamos la solución real''. Después del demo exitoso, en el siguiente sprint implementamos Elasticsearch correctamente.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (33, N'Un compañero llevaba dos días intentando conectar su app de .NET con SQL Server y no podía. En vez de darle el connection string correcto, me senté con él y le pregunté: ''¿Qué error te da exactamente?''. Era un problema de autenticación. Le enseñé a leer el error completo, a verificar que SQL Server estuviera corriendo, a probar la conexión desde SSMS primero, y después desde código. Tardamos una hora, pero al final él entendió el proceso completo de debugging de conexiones. Una semana después, otro compañero tuvo un error similar y él pudo ayudarlo solo.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (34, N'En mi proyecto de TT, necesitaba una base de datos vectorial y un servicio de embeddings. No tenía presupuesto para servicios cloud premium. Usé Qdrant en Docker (gratis y open-source) para la base de datos vectorial, y el tier gratuito de OpenAI para los embeddings durante desarrollo. Para SQL Server, usé la imagen Docker gratuita en vez de licencia. Todo el pipeline corre en mi laptop con Docker Compose. El costo total fue $0 en infraestructura. Aprendí que con Docker y herramientas open-source puedes construir sistemas bastante robustos sin gastar.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (35, N'En un code review, noté que un compañero no manejaba excepciones en sus controllers — todas las respuestas eran 200 OK aunque hubiera error. En vez de solo rechazar su PR, le envié un mensaje privado: ''Hey, vi tu PR. La lógica de negocio está muy bien. Solo noté que los controllers no manejan errores — si algo falla en la BD, el usuario recibe un 200 vacío en vez de un 500 con mensaje de error. ¿Qué te parece si agregamos un middleware de exception handling? Puedo mostrarte un ejemplo que tengo en mi módulo''. Aceptó, implementó el middleware, y ahora lo usa en todos sus controllers.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (36, N'En mis prácticas, el equipo usaba Azure DevOps para control de versiones y yo estaba acostumbrado a GitHub. Al principio me frustraba porque la interfaz era diferente y los PRs funcionaban distinto. En vez de quejarme, dediqué un fin de semana a explorar Azure DevOps: creé un repo de prueba, practiqué branches, PRs, y pipelines. Descubrí que tiene features que GitHub no tiene, como las work items integradas con los commits. Al mes ya me sentía cómodo y hasta le enseñé algunos trucos de Azure DevOps a un compañero nuevo. Aprendí que la incomodidad inicial con una herramienta nueva no significa que sea mala.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (37, N'En mi equipo de proyecto, noté que las reuniones eran tensas y nadie quería hablar de sus problemas. Implementé tres cosas: al inicio de cada reunión, cada quien compartía un ''win'' de la semana, sin importar lo pequeño. Cuando alguien resolvía un bug difícil, lo celebrábamos en el grupo. Y cuando alguien cometía un error, yo era el primero en compartir un error mío similar para normalizar que todos nos equivocamos. En unas semanas, el equipo pasó de reuniones tensas a reuniones donde la gente pedía ayuda sin miedo. El profesor notó el cambio y nos dio puntos extra por la dinámica del equipo.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (38, N'En mi proyecto de TT, un bug en el pipeline de scraping causaba que se guardaran preguntas duplicadas en la base de datos. Llevaba 3 días debuggeando. Primer intento: revisé la lógica de hashing — estaba correcta. Segundo intento: verifiqué la normalización del texto — también correcta. Tercer intento: puse logs detallados en cada paso y descubrí que el problema era de concurrencia: cuando dos scrapers encontraban la misma pregunta en diferentes fuentes, ambos verificaban que no existía (true), y ambos la insertaban. La solución fue agregar un unique constraint en la BD + try-catch específico. La persistencia fue clave, pero cada intento me dio información nueva.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (39, N'En séptimo semestre tenía servicio social, prácticas profesionales y 5 materias al mismo tiempo. Las primeras dos semanas intenté hacerlo todo y dormía 4 horas. Me di cuenta de que así no iba a durar el semestre. Establecí un horario fijo: lunes a viernes de 8-6 para escuela y prácticas, sábados 4 horas para servicio social, y domingos libres sin excepción. Aprendí a ser eficiente en mis horas de trabajo en vez de trabajar más horas. También hablé con mi jefe de prácticas y ajustamos mi horario. Pasé todas mis materias y no me enfermé. Aprendí que descansar no es flojera, es estrategia.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (40, N'En mis prácticas, mi supervisor viajó dos semanas y me dejó a cargo de terminar un módulo. No tenía a quién preguntar decisiones del día a día. Lo primero que hice fue crear un plan con las tareas pendientes, estimaciones y dudas que podrían surgir. Le mandé el plan por correo para que lo validara antes de irse. Durante las dos semanas, avancé según el plan y documenté cada decisión que tomé y por qué. Cuando tenía dudas bloqueantes, las resolvía investigando y le dejaba un mensaje explicando qué decidí y por qué, para que validara cuando pudiera. Cuando regresó, revisó todo y solo cambió una cosa menor. Me dijo que confiaba en dejarme más responsabilidades.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (41, N'En mis prácticas, al final de los 6 meses, mi supervisor me nominó para el reconocimiento de ''mejor practicante del semestre''. Lo que hice fue simplemente hacer bien mi trabajo: entregaba antes de los deadlines, documentaba todo, ayudaba a otros practicantes cuando podía, y proponía mejoras en vez de solo ejecutar. Lo que más me enorgulleció fue que en la ceremonia, mi supervisor mencionó que uno de mis módulos redujo el tiempo de generación de reportes de 45 minutos a 3 minutos. Pero también reconocí que sin la mentoria de mi supervisor y la paciencia de mis compañeros, no habría logrado tanto.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (42, N'En mis prácticas tuve que presentar los avances técnicos del sprint al gerente de operaciones, que no era técnico. Mis primeros reportes eran demasiado técnicos: hablaba de migrations, endpoints y refactoring. Vi que no conectaba. Cambié mi enfoque: empecé a presentar en términos de impacto de negocio. En vez de ''implementamos 5 endpoints de la API'', decía ''ahora los usuarios pueden generar sus reportes en 3 clics en vez de 10''. En vez de ''refactorizamos la capa de datos'', decía ''redujimos el tiempo de carga de 8 segundos a 1 segundo''. El gerente empezó a hacer preguntas y a interesarse genuinamente en nuestros sprints.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (43, N'Mi supervisor decidió usar una librería de JavaScript que yo consideraba poco mantenida (no tenía actualizaciones en 2 años). Le expresé mi preocupación con datos: le mostré el repo de GitHub con los issues abiertos y la fecha del último commit. Escuchó pero decidió mantener la librería porque el equipo ya la conocía y el deadline era ajustado. Acepté la decisión y la implementé lo mejor posible, pero dejé documentado en el README qué alternativas había y por qué las sugerí. Tres meses después, cuando hubo un bug por la librería, mi supervisor me pidió liderar la migración a la alternativa que yo había sugerido. No dije ''te lo dije'', solo empecé a migrar.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (44, N'En mis prácticas, noté que cada viernes alguien del equipo dedicaba 2 horas a generar un reporte de Excel con los bugs resueltos de la semana para enviárselo al gerente. Era copiar datos de Azure DevOps a Excel manualmente. Escribí un script en PowerShell que consultaba la API de Azure DevOps, filtraba los work items cerrados en la semana, y generaba el Excel automáticamente. Lo publiqué como una GitHub Action que corría los viernes a las 8 AM y enviaba el Excel por correo. El equipo ahorraba 8 horas al mes y el reporte ya no tenía errores de copiar y pegar.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (45, N'En mis prácticas, mi supervisor me pidió que en el reporte de avance del sprint marcáramos como ''completadas'' 3 tareas que estaban al 80% para que el dashboard se viera bien ante el director. Me incomodaba porque era inflar los números. Le dije: ''Entiendo que quieres mostrar buen progreso, pero si marcamos incompletas como completas y después fallan en producción, va a ser peor. ¿Qué te parece si las dejamos como están y agregamos una nota explicando que están al 80% y se terminan esta semana?''. Aceptó y el director valoró la transparencia. Mi supervisor después me agradeció porque dice que le ayudó a cambiar cómo reportaba.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (46, N'En mi equipo de prácticas, llegó un practicante nuevo que sabía mucho de CSS y animaciones web. Yo me consideraba buen desarrollador pero mi frontend siempre se veía genérico. En vez de ignorarlo porque tenía menos experiencia, le pedí que me enseñara cómo hacía sus layouts con CSS Grid y Flexbox. En una sesión de 2 horas aprendí más de CSS que en años de tutorials. Apliqué lo que me enseñó en el dashboard que estaba construyendo y mi supervisor notó la diferencia visual. En la retrospectiva, reconocí públicamente que el practicante nuevo me había enseñado a hacer mejor frontend.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (47, N'Mi profesor pidió que en 4 semanas desarrolláramos un e-commerce completo con carrito, pagos, inventario y sistema de recomendaciones con IA. Con un equipo de 3 personas era imposible. En vez de solo quejarme, hice un desglose de horas estimadas para cada módulo y se lo presenté: ''Profesor, con 3 personas y 4 semanas tenemos ~360 horas-persona. El e-commerce básico toma ~300 horas, las recomendaciones con IA al menos ~200 más. ¿Podemos negociar el alcance?''. Propuse entregar el e-commerce funcional con un módulo de recomendaciones simplificado basado en categorías, no IA. Aceptó y entregamos con 9.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (48, N'En mi proyecto de ingeniería de software, nuestro equipo hacía el backend API y otro equipo hacía el frontend en React. Al principio tuvimos muchos problemas: ellos esperaban un formato de respuesta y nosotros devolvíamos otro. Propuse una reunión conjunta donde definimos un contrato de API: documentamos cada endpoint en Swagger con examples de request y response. Creé un ambiente de staging donde ellos podían probar contra nuestra API en desarrollo. También establecimos un canal de Slack compartido para resolver dudas rápido. La integración final tomó solo 2 horas en vez de los 3 días que tardó el semestre anterior con otro equipo.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (49, N'En época de finales de séptimo semestre, tenía 3 exámenes, 2 entregas de proyecto y mi servicio social. Empecé a dormir mal y a sentirme abrumado. En vez de seguir hasta tronarme, implementé tres cosas: empecé a ir al gimnasio 30 minutos diarios aunque sintiera que ''no tenía tiempo'' (paradójicamente me daba más energía), usé la técnica Pomodoro para estudiar (25 min estudio, 5 min descanso), y hablé con un amigo que estaba en la misma situación para no sentirme solo. También prioricé: identifiqué que una materia ya la tenía casi asegurada y le dediqué menos tiempo. Pasé todo y aprendí que manejar el estrés es una habilidad que se practica, no algo que se tiene o no.', 9);
    INSERT INTO ExampleAnswers (BehavioralQuestionId, AnswerText, Score) VALUES (50, N'Mi mayor debilidad es la comunicación en presentaciones orales. Me pongo nervioso, hablo rápido y me cuesta estructurar mis ideas frente a un grupo. Para mejorarlo, me ofrezco voluntariamente a presentar en clase aunque me cueste — la práctica es la única forma. También empecé a grabarme practicando presentaciones y a verme para identificar qué mejorar. Un compañero me sugirió que estructurara mis presentaciones con la regla del 3: tres puntos principales, tres ejemplos, tres conclusiones. He mejorado bastante, pero sé que todavía me falta. Lo importante es que ya no evito las presentaciones.', 9);

    PRINT 'Seed: 50 preguntas conductuales insertadas.';
END
ELSE
BEGIN
    PRINT 'Seed: BehavioralQuestions ya tiene datos, omitiendo.';
END
GO