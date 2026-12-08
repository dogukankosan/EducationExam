-- 0007: Mistral (4) and Cerebras (5) provider types were removed from the app (no usable free tier).
-- Rows of those types can no longer be used, so they are removed; the constraint keeps the column in sync with the enum.

DELETE FROM dbo.AiProviders WHERE ProviderType NOT IN (1, 2, 3);
GO

ALTER TABLE dbo.AiProviders WITH CHECK
    ADD CONSTRAINT CK_AiProviders_ProviderType CHECK (ProviderType IN (1, 2, 3));
