-- 0011: Users report faulty questions (wrong key, typo, ...); admins resolve or reject.
CREATE TABLE dbo.QuestionReports
(
    Id               INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_QuestionReports PRIMARY KEY,
    QuestionId       INT           NOT NULL CONSTRAINT FK_QuestionReports_Questions REFERENCES dbo.Questions (Id) ON DELETE CASCADE,
    UserId           INT           NOT NULL CONSTRAINT FK_QuestionReports_Users REFERENCES dbo.Users (Id),
    ExamId           BIGINT        NULL     CONSTRAINT FK_QuestionReports_Exams REFERENCES dbo.Exams (Id),
    Reason           TINYINT       NOT NULL CONSTRAINT CK_QuestionReports_Reason CHECK (Reason BETWEEN 1 AND 5),
    Note             NVARCHAR(500) NULL,
    Status           TINYINT       NOT NULL CONSTRAINT DF_QuestionReports_Status DEFAULT (1)
                                            CONSTRAINT CK_QuestionReports_Status CHECK (Status BETWEEN 1 AND 3), -- 1 Open, 2 Resolved, 3 Rejected
    AdminNote        NVARCHAR(500) NULL,
    CreatedAt        DATETIME2(3)  NOT NULL,
    ResolvedAt       DATETIME2(3)  NULL,
    ResolvedByUserId INT           NULL     CONSTRAINT FK_QuestionReports_ResolvedBy REFERENCES dbo.Users (Id)
);
-- One open report per user and question (also makes double submits harmless).
CREATE UNIQUE INDEX UX_QuestionReports_OpenPerUser ON dbo.QuestionReports (QuestionId, UserId) WHERE Status = 1;
CREATE INDEX IX_QuestionReports_Status ON dbo.QuestionReports (Status, CreatedAt DESC) INCLUDE (QuestionId);
CREATE INDEX IX_QuestionReports_Question ON dbo.QuestionReports (QuestionId, Status);
CREATE INDEX IX_QuestionReports_Exam ON dbo.QuestionReports (ExamId, UserId) WHERE ExamId IS NOT NULL;
GO
