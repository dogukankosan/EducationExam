-- 0001: Initial schema
-- All timestamps are UTC (DATETIME2(3)).

/* ---------- Users & auth ---------- */
CREATE TABLE dbo.Users
(
    Id                 INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    UserName           VARCHAR(50)       NOT NULL,   -- stored lower-case, [a-z0-9._]
    FullName           NVARCHAR(100)     NOT NULL,
    PasswordHash       VARCHAR(256)      NOT NULL,
    Role               TINYINT           NOT NULL CONSTRAINT CK_Users_Role CHECK (Role IN (1, 2)), -- 1 Admin, 2 User
    IsActive           BIT               NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
    MustChangePassword BIT               NOT NULL CONSTRAINT DF_Users_MustChangePassword DEFAULT (0),
    Theme              TINYINT           NOT NULL CONSTRAINT DF_Users_Theme DEFAULT (1) CONSTRAINT CK_Users_Theme CHECK (Theme IN (1, 2)), -- 1 Light, 2 Dark
    SecurityStamp      UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_Users_SecurityStamp DEFAULT (NEWID()), -- changes revoke tokens
    FailedLoginCount   SMALLINT          NOT NULL CONSTRAINT DF_Users_FailedLoginCount DEFAULT (0),
    LockoutEndUtc      DATETIME2(3)      NULL,
    LastLoginUtc       DATETIME2(3)      NULL,
    CreatedAtUtc       DATETIME2(3)      NOT NULL CONSTRAINT DF_Users_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedAtUtc       DATETIME2(3)      NULL,
    RowVer             ROWVERSION        NOT NULL
);
CREATE UNIQUE INDEX UX_Users_UserName ON dbo.Users (UserName);

CREATE TABLE dbo.RefreshTokens
(
    Id                BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_RefreshTokens PRIMARY KEY,
    UserId            INT          NOT NULL CONSTRAINT FK_RefreshTokens_Users REFERENCES dbo.Users (Id),
    TokenHash         BINARY(32)   NOT NULL,          -- SHA-256 of the raw token
    ExpiresAtUtc      DATETIME2(3) NOT NULL,
    CreatedAtUtc      DATETIME2(3) NOT NULL CONSTRAINT DF_RefreshTokens_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CreatedByIp       VARCHAR(45)  NULL,
    RevokedAtUtc      DATETIME2(3) NULL,
    ReplacedByTokenId BIGINT       NULL
);
CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash ON dbo.RefreshTokens (TokenHash);
CREATE INDEX IX_RefreshTokens_UserId_Active ON dbo.RefreshTokens (UserId) INCLUDE (ExpiresAtUtc) WHERE RevokedAtUtc IS NULL;

CREATE TABLE dbo.ApiClients
(
    Id           INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApiClients PRIMARY KEY,
    Name         NVARCHAR(100) NOT NULL,
    KeyHash      BINARY(32)    NOT NULL,              -- SHA-256 of the raw key
    IsActive     BIT           NOT NULL CONSTRAINT DF_ApiClients_IsActive DEFAULT (1),
    CreatedAtUtc DATETIME2(3)  NOT NULL CONSTRAINT DF_ApiClients_CreatedAtUtc DEFAULT (SYSUTCDATETIME())
);
CREATE UNIQUE INDEX UX_ApiClients_KeyHash ON dbo.ApiClients (KeyHash);
CREATE UNIQUE INDEX UX_ApiClients_Name ON dbo.ApiClients (Name);

/* ---------- Settings ---------- */
CREATE TABLE dbo.Settings
(
    [Key]        VARCHAR(100)   NOT NULL CONSTRAINT PK_Settings PRIMARY KEY,
    Value        NVARCHAR(MAX)  NOT NULL,
    IsEncrypted  BIT            NOT NULL CONSTRAINT DF_Settings_IsEncrypted DEFAULT (0),
    Description  NVARCHAR(250)  NULL,
    UpdatedAtUtc DATETIME2(3)   NOT NULL CONSTRAINT DF_Settings_UpdatedAtUtc DEFAULT (SYSUTCDATETIME())
);

/* ---------- Question bank ---------- */
CREATE TABLE dbo.Categories
(
    Id           INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Categories PRIMARY KEY,
    ParentId     INT           NULL CONSTRAINT FK_Categories_Parent REFERENCES dbo.Categories (Id),
    Name         NVARCHAR(100) NOT NULL,
    SortOrder    INT           NOT NULL CONSTRAINT DF_Categories_SortOrder DEFAULT (0),
    IsActive     BIT           NOT NULL CONSTRAINT DF_Categories_IsActive DEFAULT (1),
    CreatedAtUtc DATETIME2(3)  NOT NULL CONSTRAINT DF_Categories_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedAtUtc DATETIME2(3)  NULL
);
CREATE UNIQUE INDEX UX_Categories_Parent_Name ON dbo.Categories (ParentId, Name);

CREATE TABLE dbo.DifficultyLevels
(
    Id        TINYINT       NOT NULL CONSTRAINT PK_DifficultyLevels PRIMARY KEY,
    Name      NVARCHAR(50)  NOT NULL,
    Points    DECIMAL(5,2)  NOT NULL CONSTRAINT CK_DifficultyLevels_Points CHECK (Points > 0),
    SortOrder TINYINT       NOT NULL
);

CREATE TABLE dbo.AiProviders
(
    Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AiProviders PRIMARY KEY,
    Name            NVARCHAR(100) NOT NULL,
    ProviderType    TINYINT       NOT NULL,           -- see Domain.AiProviderType
    Model           VARCHAR(100)  NOT NULL,
    BaseUrl         VARCHAR(300)  NULL,
    ApiKeyEncrypted NVARCHAR(MAX) NULL,               -- AES encrypted, base64
    SupportsImage   BIT           NOT NULL CONSTRAINT DF_AiProviders_SupportsImage DEFAULT (0),
    Priority        INT           NOT NULL CONSTRAINT DF_AiProviders_Priority DEFAULT (0),
    IsActive        BIT           NOT NULL CONSTRAINT DF_AiProviders_IsActive DEFAULT (1),
    CreatedAtUtc    DATETIME2(3)  NOT NULL CONSTRAINT DF_AiProviders_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedAtUtc    DATETIME2(3)  NULL
);
CREATE UNIQUE INDEX UX_AiProviders_Name ON dbo.AiProviders (Name);

CREATE TABLE dbo.Questions
(
    Id               INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Questions PRIMARY KEY,
    CategoryId       INT            NOT NULL CONSTRAINT FK_Questions_Categories REFERENCES dbo.Categories (Id),
    DifficultyId     TINYINT        NOT NULL CONSTRAINT FK_Questions_DifficultyLevels REFERENCES dbo.DifficultyLevels (Id),
    Text             NVARCHAR(2000) NOT NULL,
    OptionA          NVARCHAR(500)  NOT NULL,
    OptionB          NVARCHAR(500)  NOT NULL,
    OptionC          NVARCHAR(500)  NOT NULL,
    OptionD          NVARCHAR(500)  NOT NULL,
    OptionE          NVARCHAR(500)  NOT NULL,
    CorrectOption    CHAR(1)        NOT NULL CONSTRAINT CK_Questions_CorrectOption CHECK (CorrectOption IN ('A','B','C','D','E')),
    Explanation      NVARCHAR(2000) NOT NULL,
    ImagePath        NVARCHAR(260)  NULL,             -- relative to Uploads/
    Status           TINYINT        NOT NULL CONSTRAINT CK_Questions_Status CHECK (Status IN (1, 2, 3)), -- 1 Draft, 2 Published, 3 Archived
    Source           TINYINT        NOT NULL CONSTRAINT CK_Questions_Source CHECK (Source IN (1, 2, 3)), -- 1 Manual, 2 Import, 3 AI
    AiProviderId     INT            NULL CONSTRAINT FK_Questions_AiProviders REFERENCES dbo.AiProviders (Id),
    TextHash         AS CAST(HASHBYTES('SHA2_256', Text) AS BINARY(32)) PERSISTED, -- duplicate detection
    CreatedByUserId  INT            NOT NULL CONSTRAINT FK_Questions_CreatedBy REFERENCES dbo.Users (Id),
    ApprovedByUserId INT            NULL CONSTRAINT FK_Questions_ApprovedBy REFERENCES dbo.Users (Id),
    ApprovedAtUtc    DATETIME2(3)   NULL,
    CreatedAtUtc     DATETIME2(3)   NOT NULL CONSTRAINT DF_Questions_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    UpdatedAtUtc     DATETIME2(3)   NULL,
    RowVer           ROWVERSION     NOT NULL
);
-- Random draw for exams: only published questions
CREATE INDEX IX_Questions_Published_Pool ON dbo.Questions (CategoryId, DifficultyId) WHERE Status = 2;
-- Admin lists (drafts / filters)
CREATE INDEX IX_Questions_Status_CreatedAt ON dbo.Questions (Status, CreatedAtUtc DESC) INCLUDE (CategoryId, DifficultyId, Source);
CREATE INDEX IX_Questions_TextHash ON dbo.Questions (TextHash);

/* ---------- Exams ---------- */
CREATE TABLE dbo.Exams
(
    Id              BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Exams PRIMARY KEY,
    UserId          INT           NOT NULL CONSTRAINT FK_Exams_Users REFERENCES dbo.Users (Id),
    Status          TINYINT       NOT NULL CONSTRAINT CK_Exams_Status CHECK (Status IN (1, 2, 3)), -- 1 InProgress, 2 Completed, 3 TimedOut
    FilterJson      NVARCHAR(1000) NOT NULL,          -- selected categories / difficulties
    QuestionCount   TINYINT       NOT NULL,
    DurationMinutes SMALLINT      NOT NULL,
    StartedAtUtc    DATETIME2(3)  NOT NULL CONSTRAINT DF_Exams_StartedAtUtc DEFAULT (SYSUTCDATETIME()),
    ExpiresAtUtc    DATETIME2(3)  NOT NULL,
    FinishedAtUtc   DATETIME2(3)  NULL,
    CorrectCount    TINYINT       NOT NULL CONSTRAINT DF_Exams_CorrectCount DEFAULT (0),
    WrongCount      TINYINT       NOT NULL CONSTRAINT DF_Exams_WrongCount DEFAULT (0),
    BlankCount      TINYINT       NOT NULL CONSTRAINT DF_Exams_BlankCount DEFAULT (0),
    Net             DECIMAL(6,2)  NOT NULL CONSTRAINT DF_Exams_Net DEFAULT (0),
    Score           DECIMAL(8,2)  NOT NULL CONSTRAINT DF_Exams_Score DEFAULT (0),
    RowVer          ROWVERSION    NOT NULL
);
-- One active exam per user (refresh resumes it, parallel exams blocked)
CREATE UNIQUE INDEX UX_Exams_User_InProgress ON dbo.Exams (UserId) WHERE Status = 1;
-- User history
CREATE INDEX IX_Exams_User_StartedAt ON dbo.Exams (UserId, StartedAtUtc DESC) INCLUDE (Status, Score, Net);
-- League rankings by period
CREATE INDEX IX_Exams_Finished_League ON dbo.Exams (FinishedAtUtc)
    INCLUDE (UserId, Score, Net, CorrectCount, WrongCount, BlankCount) WHERE Status IN (2, 3);

CREATE TABLE dbo.ExamQuestions
(
    ExamId         BIGINT       NOT NULL CONSTRAINT FK_ExamQuestions_Exams REFERENCES dbo.Exams (Id),
    OrderNo        TINYINT      NOT NULL,
    QuestionId     INT          NOT NULL CONSTRAINT FK_ExamQuestions_Questions REFERENCES dbo.Questions (Id),
    Points         DECIMAL(5,2) NOT NULL,             -- snapshot at exam start
    CorrectOption  CHAR(1)      NOT NULL,             -- snapshot at exam start
    SelectedOption CHAR(1)      NULL CONSTRAINT CK_ExamQuestions_SelectedOption CHECK (SelectedOption IN ('A','B','C','D','E')),
    AnsweredAtUtc  DATETIME2(3) NULL,
    IsCorrect      BIT          NULL,                 -- set on finish
    EarnedPoints   DECIMAL(6,2) NULL,                 -- set on finish (+points / -points*penalty / 0)
    CONSTRAINT PK_ExamQuestions PRIMARY KEY (ExamId, OrderNo)
);
CREATE UNIQUE INDEX UX_ExamQuestions_Exam_Question ON dbo.ExamQuestions (ExamId, QuestionId);
CREATE INDEX IX_ExamQuestions_QuestionId ON dbo.ExamQuestions (QuestionId);

/* ---------- Logs (Serilog) ---------- */
CREATE TABLE dbo.Logs
(
    Id              BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Logs PRIMARY KEY,
    TimeStamp       DATETIMEOFFSET(7) NOT NULL,
    Level           NVARCHAR(16)      NOT NULL,
    Message         NVARCHAR(MAX)     NULL,
    MessageTemplate NVARCHAR(MAX)     NULL,
    Exception       NVARCHAR(MAX)     NULL,
    Properties      NVARCHAR(MAX)     NULL,
    CorrelationId   VARCHAR(64)       NULL,
    UserId          INT               NULL,
    RequestPath     NVARCHAR(400)     NULL,
    ClientIp        VARCHAR(45)       NULL
);
CREATE INDEX IX_Logs_TimeStamp ON dbo.Logs (TimeStamp DESC) INCLUDE (Level);
CREATE INDEX IX_Logs_Level_TimeStamp ON dbo.Logs (Level, TimeStamp DESC);
CREATE INDEX IX_Logs_CorrelationId ON dbo.Logs (CorrelationId) WHERE CorrelationId IS NOT NULL;
