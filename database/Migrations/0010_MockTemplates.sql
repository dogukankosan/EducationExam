-- 0010: Mock exam templates (admin-defined, e.g. "KPSS GY-GK": Türkçe 30, Matematik 30, ... / 130 min).
CREATE TABLE dbo.MockTemplates
(
    Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MockTemplates PRIMARY KEY,
    Name            NVARCHAR(100) NOT NULL,
    Description     NVARCHAR(500) NULL,
    DurationMinutes SMALLINT      NOT NULL CONSTRAINT CK_MockTemplates_Duration CHECK (DurationMinutes BETWEEN 5 AND 300),
    IsActive        BIT           NOT NULL CONSTRAINT DF_MockTemplates_IsActive DEFAULT (1),
    CreatedAt       DATETIME2(3)  NOT NULL,
    UpdatedAt       DATETIME2(3)  NULL
);
CREATE UNIQUE INDEX UX_MockTemplates_Name ON dbo.MockTemplates (Name);

CREATE TABLE dbo.MockTemplateSections
(
    TemplateId    INT           NOT NULL CONSTRAINT FK_MockTemplateSections_Templates REFERENCES dbo.MockTemplates (Id) ON DELETE CASCADE,
    SortOrder     TINYINT       NOT NULL,
    Name          NVARCHAR(100) NOT NULL,
    CategoryId    INT           NOT NULL CONSTRAINT FK_MockTemplateSections_Categories REFERENCES dbo.Categories (Id),
    QuestionCount TINYINT       NOT NULL CONSTRAINT CK_MockTemplateSections_Count CHECK (QuestionCount BETWEEN 1 AND 200),
    CONSTRAINT PK_MockTemplateSections PRIMARY KEY (TemplateId, SortOrder)
);
CREATE INDEX IX_MockTemplateSections_CategoryId ON dbo.MockTemplateSections (CategoryId);
GO

ALTER TABLE dbo.Exams ADD MockTemplateId INT NULL CONSTRAINT FK_Exams_MockTemplates REFERENCES dbo.MockTemplates (Id);
ALTER TABLE dbo.ExamQuestions ADD SectionNo TINYINT NULL; -- mock exams: 1-based section of the template snapshot
GO
