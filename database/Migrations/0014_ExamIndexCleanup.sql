-- 0014: Index housekeeping.
-- Deleting a mock template checks "has any exam used it?"; without an index that scanned all of Exams.
-- Filtered: only mock exams carry a template, so the index stays small.
CREATE INDEX IX_Exams_MockTemplateId ON dbo.Exams (MockTemplateId) WHERE MockTemplateId IS NOT NULL;
GO

-- IX_Exams_UserId (0004) is redundant: IX_Exams_User_StartedAt also leads with UserId and includes Status,
-- so the same seeks use it; dropping saves a write on every exam insert/update.
DROP INDEX IX_Exams_UserId ON dbo.Exams;
GO
