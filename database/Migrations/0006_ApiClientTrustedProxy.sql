-- 0006: API clients that are reverse proxies (the Web UI) may forward the real client IP via X-Forwarded-For

ALTER TABLE dbo.ApiClients ADD IsTrustedProxy BIT NOT NULL CONSTRAINT DF_ApiClients_IsTrustedProxy DEFAULT (0);
GO

UPDATE dbo.ApiClients SET IsTrustedProxy = 1 WHERE Name = 'Web';