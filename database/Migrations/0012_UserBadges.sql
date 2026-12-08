-- 0012: Earned badges (catalog lives in code: Application/Features/Badges/BadgeCatalog.cs).
CREATE TABLE dbo.UserBadges
(
    UserId    INT          NOT NULL CONSTRAINT FK_UserBadges_Users REFERENCES dbo.Users (Id),
    BadgeCode VARCHAR(40)  NOT NULL,
    EarnedAt  DATETIME2(3) NOT NULL,
    CONSTRAINT PK_UserBadges PRIMARY KEY (UserId, BadgeCode)
);
GO
