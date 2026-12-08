-- 0005: AI provider usage status, extra provider types (4 Mistral, 5 Cerebras are app-side enum values)

ALTER TABLE dbo.AiProviders ADD
    LastUsedAt  DATETIME2(3)  NULL,
    LastError   NVARCHAR(500) NULL,
    LastErrorAt DATETIME2(3)  NULL;