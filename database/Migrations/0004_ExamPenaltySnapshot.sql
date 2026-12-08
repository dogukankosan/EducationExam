-- 0004: Snapshot the wrong-answer penalty ratio per exam (settings may change later)
ALTER TABLE dbo.Exams ADD WrongPenaltyRatio DECIMAL(4,3) NOT NULL
    CONSTRAINT DF_Exams_WrongPenaltyRatio DEFAULT (0.25)
    CONSTRAINT CK_Exams_WrongPenaltyRatio CHECK (WrongPenaltyRatio BETWEEN 0 AND 1);
GO

-- Background job: find expired in-progress exams quickly
CREATE INDEX IX_Exams_InProgress_ExpiresAt ON dbo.Exams (ExpiresAt) WHERE Status = 1;
GO

-- Draw: "has this user seen this question?" lookups
CREATE INDEX IX_Exams_UserId ON dbo.Exams (UserId) INCLUDE (Status);
