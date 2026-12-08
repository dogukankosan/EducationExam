-- 0013: Question quality stats (correct rate, option distribution) read ExamQuestions by question.
-- Same key as before, now covering the stats columns so the admin dashboard does not touch the base table.
DROP INDEX IX_ExamQuestions_QuestionId ON dbo.ExamQuestions;
CREATE INDEX IX_ExamQuestions_QuestionId ON dbo.ExamQuestions (QuestionId) INCLUDE (SelectedOption, IsCorrect, EarnedPoints);
GO
