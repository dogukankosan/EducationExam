-- 0008: Profile picture. Relative path under Uploads (e.g. "Images/Avatars/2026/12/{guid}.webp"); NULL = initials are shown.

ALTER TABLE dbo.Users ADD AvatarPath VARCHAR(200) NULL;
