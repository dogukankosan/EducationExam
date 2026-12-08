-- 0009: Exam modes. 1 Standard (timed, league), 2 Practice (untimed, instant feedback),
--       3 Review (re-solve wrong/blank questions, like practice), 4 Mock (template-based, timed, league).
ALTER TABLE dbo.Exams ADD Mode TINYINT NOT NULL
    CONSTRAINT DF_Exams_Mode DEFAULT (1)
    CONSTRAINT CK_Exams_Mode CHECK (Mode IN (1, 2, 3, 4));
GO

-- League counts only Standard and Mock exams.
DROP INDEX IX_Exams_Finished_League ON dbo.Exams;
CREATE INDEX IX_Exams_Finished_League ON dbo.Exams (FinishedAt)
    INCLUDE (UserId, Score, Net, CorrectCount, WrongCount, BlankCount)
    WHERE Status IN (2, 3) AND Mode IN (1, 4);
GO

-- "Wrong questions" pool: the user's finished exams, newest first.
CREATE INDEX IX_Exams_User_Finished ON dbo.Exams (UserId, FinishedAt DESC) WHERE Status IN (2, 3);
GO
