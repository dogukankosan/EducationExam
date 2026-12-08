-- 0002: Reference data (editable later from admin panel)

INSERT INTO dbo.DifficultyLevels (Id, Name, Points, SortOrder) VALUES
(1, N'Kolay', 1, 1),
(2, N'Orta',  3, 2),
(3, N'Zor',   5, 3);

INSERT INTO dbo.Settings ([Key], Value, Description) VALUES
('Exam.QuestionCount',        N'20',         N'Bir sınavdaki soru sayısı'),
('Exam.DurationMinutes',      N'60',         N'Sınav süresi (dakika)'),
('Scoring.WrongPenaltyRatio', N'0.25',       N'Yanlış cevapta düşülecek puan oranı (4 yanlış 1 doğru = 0.25)'),
('League.TimeZone',           N'Europe/Istanbul', N'Lig dönem hesaplarında kullanılan saat dilimi'),
('Upload.MaxImageSizeKb',     N'5120',       N'Yüklenebilecek en büyük görsel boyutu (KB)'),
('Upload.MaxImageWidth',      N'1200',       N'Görsellerin küçültüleceği en büyük genişlik (px)');

DECLARE @Msu INT, @Kpss INT, @MsuFen INT, @MsuSosyal INT;

INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES (NULL, N'MSÜ', 1);
SET @Msu = SCOPE_IDENTITY();
INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES (NULL, N'KPSS', 2);
SET @Kpss = SCOPE_IDENTITY();
INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES (NULL, N'Genel Kültür', 3);

INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES (@Msu, N'Türkçe', 1), (@Msu, N'Matematik', 2);
INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES (@Msu, N'Fen', 3);
SET @MsuFen = SCOPE_IDENTITY();
INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES (@Msu, N'Sosyal', 4);
SET @MsuSosyal = SCOPE_IDENTITY();

INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES
(@MsuFen, N'Fizik', 1), (@MsuFen, N'Kimya', 2), (@MsuFen, N'Biyoloji', 3),
(@MsuSosyal, N'Tarih', 1), (@MsuSosyal, N'Coğrafya', 2), (@MsuSosyal, N'Felsefe', 3), (@MsuSosyal, N'Din Kültürü', 4);

INSERT INTO dbo.Categories (ParentId, Name, SortOrder) VALUES
(@Kpss, N'Türkçe', 1), (@Kpss, N'Matematik', 2), (@Kpss, N'Tarih', 3),
(@Kpss, N'Coğrafya', 4), (@Kpss, N'Vatandaşlık', 5), (@Kpss, N'Güncel Bilgiler', 6);
