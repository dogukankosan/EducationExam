# EducationExam — Project Specification

KPSS / MSÜ exam preparation platform. Code in English, UI in Turkish only.

## Stack
- .NET 10 (`net10.0`), ASP.NET Core Web API + separate static Web UI (HTML, CSS, Bootstrap 5.3, vanilla JS)
- MS SQL Server 2025 (`.\SQL2025`), Dapper for data access
- Serilog, FluentValidation, JWT
- Mobile client planned later → all business logic lives in API + DB; UI JS only for UX

## Architecture
```
src/EducationExam.Domain          Entities, enums, constants (no dependencies)
src/EducationExam.Application     Services, DTOs, validators, interfaces, business rules
src/EducationExam.Infrastructure  Dapper repositories, JWT, hashing/encryption, AI providers, image processing
src/EducationExam.Api             Controllers, auth, role policies, API key, rate limiting, logging, error handling
src/EducationExam.Web             UI shell (Razor layout only, no data access) + YARP proxy to the API, Turkish only
database/                         Versioned SQL scripts (indexes, constraints)
tests/EducationExam.Tests         Unit + integration tests
```

## Security
- JWT access token: 45 min; refresh token: 7 days, stored hashed in DB, rotated on use
- Deactivating a user revokes their tokens immediately
- `X-Api-Key` per client (web, mobile later)
- Rate limiting: 120 req/min per user (or IP when anonymous); login 30 req/min per IP (a classroom behind one NAT IP fits; per-account brute force is stopped by lockout); refresh 120 req/min per IP (separate policy). Configurable: `RateLimiting:PermitPerMinute`, `LoginPermitPerMinute`, `RefreshPermitPerMinute`
- Lockout: 5 wrong passwords → 15 min. The attempt is counted atomically in SQL *before* the password check, so parallel guesses cannot exceed the limit
- Requests over the 10 MB body limit return 413 (not 500)
- Test report: `docs/TEST_REPORT.md`
- Web: refresh token in HttpOnly + Secure + SameSite=Strict cookie (`/api/auth`), never readable by JS. Same-origin through the Web proxy, so API and UI may live on any domains
- Mobile: header `X-Client: mobile` → refresh token in body
- Refresh token rotation; reuse of a revoked token revokes all sessions of that user
- Unauthenticated requests to unknown routes get 401 (route existence is not revealed)
- Roles: `Admin`, `User` — enforced in API, mirrored in UI (UI hiding is cosmetic only)
- User id always taken from token, never from request body/route
- Passwords hashed; critical data (e.g. AI API keys) encrypted (AES)
- Password rule: min 8 chars, upper + lower + digit
- Secrets (connection string, JWT key, AI keys) never committed → `dotnet user-secrets` locally
- Custom 400 / 403 / 404 / 500 pages

## Users
- Only Admin creates users (no self-registration). Admin can edit, activate/deactivate.
- Users can see each other's league stats, but cannot act for another user.
- Admin sees everything and can also take exams.
- Each user can choose theme (light / dark).

## Questions
- 5 options (A–E), one correct answer, mandatory explanation, optional image
- Difficulty: Easy (1 pt), Medium (3 pt), Hard (5 pt)
- Categories (hierarchical, admin-managed):
  - MSÜ: Türkçe, Matematik, Fen (Fizik/Kimya/Biyoloji), Sosyal (Tarih/Coğrafya/Felsefe/Din)
  - KPSS: Türkçe, Matematik, Tarih, Coğrafya, Vatandaşlık, Güncel Bilgiler
  - Genel Kültür
- No original ÖSYM questions; similar, newly written/generated questions only
- Sources: manual entry, bulk JSON import (template provided), AI generation
- Imported and AI-generated questions land as **Draft**; Admin approves → **Published**
- Bulk import: `POST /api/admin/questions/import` (max 500); template in `docs/question-import-template.json` and `GET /api/admin/questions/import-template` (lists valid category paths). Invalid/duplicate items are skipped and reported
- Duplicate detection by text hash (trimmed, line endings normalized); archived questions are ignored
- Category names are compared with Turkish rules (`I`↔`ı`, `İ`↔`i`)
- Questions used in exams cannot be deleted (archive instead); categories with children/questions cannot be deleted (deactivate instead)

## AI
- Providers: Gemini, Groq, OpenRouter (Mistral/Cerebras removed: no free tier; enum values 4/5 must not be reused) — all via one OpenAI-compatible client (`POST {baseUrl}chat/completions`, Bearer key)
- Admin manages providers: `GET/POST/PUT/DELETE /api/admin/ai-providers`, `GET .../presets` (default URL, suggested model, key page), `POST .../{id}/test`
  - Keys AES-GCM encrypted in DB, never returned (only `••••last4`); update without key keeps the old one
  - Base URL optional (preset default), https only; suggested models may become outdated — admin edits the model name
  - Provider used by questions cannot be deleted (deactivate instead); LastUsedAt / LastError recorded
- Generation: `POST /api/admin/questions/generate` `{categoryId, difficultyId, count (1–10), topic?}`, synchronous
  - Active providers tried by priority (lower number first, then id); on error/quota/invalid JSON the next one is tried; every attempt returned
  - JSON mode requested; if a model rejects `response_format` the request is retried once without it
  - Options shuffled server-side (models favour some letters) unless an option refers to others ("A ve B", "Hiçbiri")
  - Same validation + duplicate checks as JSON import; saved as Draft, Source = Ai, AiProviderId set → admin approval required
- Image generation postponed (images added manually); candidate: Cloudflare Workers AI (FLUX)

## Exams
- 20 questions, 60 minutes, randomly drawn from the published pool by chosen categories + difficulty
- Mixed difficulty: each question scored by its own difficulty
- Scoring: correct = +points, wrong = −points/4 (of that question), blank = 0
- Timer is server-side; page refresh resumes where the user left; auto-finish on timeout
- Server validates: single answer per question, answers only within active exam and time window, exam ownership
- Result page: score, net (correct − wrong/4), per-question correct answer and explanation of the mistake
- Not enough published questions for the chosen filter → exam is not started (message shows available/required)
- Draw prefers questions the user has never seen, then random
- Points, correct option and penalty ratio are snapshotted at exam start
- Timed-out exams are closed lazily on next access and by a background job every minute (finish time = expiry time)
- Running exams are visible only to their owner; admins can view finished exams of everyone
- Modes (`Exams.Mode`): Standard=1, Practice=2, Review=3, Mock=4. Only Standard and Mock count in the league; one active exam per user regardless of mode
  - Practice (`POST /api/exams {mode:"Practice"}`): untimed (duration 0, expires after 24 h), takes as many questions as available (≤20); each answer is final and `PUT .../answers/{n}` returns 200 `{isCorrect, correctOption, explanation}` (blank not allowed, second answer 409)
  - Review ("Yanlışlarım", `mode:"Review"`): untimed like Practice; draws from questions whose latest answer in a finished exam was wrong or blank (still published), optionally filtered by categories; answered correctly → leaves the pool. `GET /api/exams/review-summary` = total + per-category counts
  - Mock (`POST /api/exams/mock {templateId}`): admin-defined template (name, duration 5–300 min, 1–20 sections of category + count, total ≤200). Questions drawn per section without duplicates, ordered by section (`ExamQuestions.SectionNo`); template snapshot stored in `FilterJson` so later template edits don't change old exams. Result shows per-section D/Y/B, net, score. Not enough questions in a section → 409 naming the section
  - Templates: `GET /api/mock-templates` (active, users), `api/admin/mock-templates` CRUD; delete of a used template deactivates it; a category used by a template cannot be deleted
- Question reports ("Hatalı soru bildir"): `POST /api/exams/{id}/questions/{orderNo}/report {reason, note}` (own exams only, server resolves the question; reasons WrongAnswer, TextError, WrongExplanation, ImageProblem, Other — Other needs a note; note ≤500). One open report per user and question (409). `GET /api/exams/{id}/reports` = order numbers the caller reported
  - Buttons on the result page and in practice/review feedback
  - Admin: `GET /api/admin/question-reports?status&questionId&page&pageSize`, `GET .../open-count`, `PUT .../{id} {status: Resolved|Rejected, adminNote}`, `PUT .../questions/{questionId}` closes all open reports of a question. Page `/admin/bildirimler`, open count badge on the "Yönetim" menu, open reports panel on the question editor

## Streaks & badges
- Streak = consecutive days (Turkey time) with a finished exam that has at least one answer (any mode); current streak counts if the last active day is today or yesterday; best streak is kept
- Badge catalog in code (`BadgeCatalog`, codes stored in `UserBadges`, never rename): streak 3/7/30 days (by best streak), solved 100/500/1000/5000 answered questions (all modes), `ace-90` (Standard/Mock, ≥10 questions, ≥90% correct), `perfect` (same, all correct)
- Evaluated when an exam finishes (user or timeout job) and lazily on read (backfill); `POST .../finish` returns `newBadges` once, shown on the result page
- `GET /api/badges/me`, `GET /api/badges/users/{id}` (any signed-in user): `currentStreak`, `bestStreak`, `activeToday`, `solvedCount`, full catalog with `earned`, `earnedAt`, `progress`/`target`
- UI: streak box on the home page, full grid on `/profil#rozetler`, earned badges on the league user page

## League
- Weekly league resets Monday 00:00; monthly and all-time rankings too
- Shows solved count, correct/wrong, points per user
- Ranking: score desc, then net desc (ties share rank); all active users listed (0 if no exams); only finished exams count
- `GET /api/league?period=Weekly|Monthly|AllTime&offset=N&page=P&pageSize=S` (offset = previous periods; pageSize default 50, max 100). Returns one page of `entries` plus `me` (caller's own row, always), `totalCount`, `activeCount` (users with exams in the period), `page`, `pageSize`. Full standings are cached 30 s server-side
- `GET /api/league/users/{id}`: user stats (period totals/ranks, per-category success, last 10 exams) visible to all users, read-only, no answers

## Web UI
- Browser talks only to the Web site; Web proxies `/api/*` and `/uploads/*` to the API (YARP) and adds `X-Api-Key` server-side (key never reaches the browser)
  - Web sets `X-Forwarded-For`; API honours it only for clients with `ApiClients.IsTrustedProxy = 1` (Web), so per-IP rate limits, lockouts and logs see the real IP
- Razor Pages provide the layout only; all data via JS → API. Pages: `/giris`, `/sifre-degistir`, `/profil`, `/hata/{code}`, `/` (start exam), `/sinav/{id}`, `/sinav/{id}/sonuc`, `/sinavlarim`, `/yanlislarim`, `/lig`, `/lig/kullanici/{id}`
- Admin pages (`data-auth="admin"`, "Yönetim" navbar menu shown only to admins):
  - `/admin/sorular`: status tabs (default Draft = awaiting approval), filters kept in the URL, bulk publish/draft/archive, delete, JSON import (template download, file or paste; imported as Draft, result with skipped items)
  - `/admin/sorular/yeni`, `/admin/sorular/{id}`: editor (save as draft or save & publish), status actions, image upload/replace/remove (only after the question is saved)
  - `/admin/kategoriler`: tree CRUD (parent picker excludes the node and its descendants), difficulty name/points
  - `/admin/yapay-zeka`: question generation form (results incl. provider attempts), provider CRUD with connection test; stored key shown only as hint, empty key on edit keeps it
  - `/admin/kullanicilar`: list/filter, create, edit (role, active), reset password, unlock
  - `/admin/ayarlar`: dynamic settings grouped, only changed values are sent
  - `/admin`: dashboard (`GET /api/admin/dashboard`, cached 60 s): active/new users, logins and exam takers today/7 days, exams finished/in progress, question bank counts, open reports, finished exams per day (14 days), exams by mode (7 days), 10 hardest/easiest published questions (≥10 answers)
  - Question quality: `GET /api/admin/questions/{id}/stats` (attempts, correct/wrong/blank, correct rate, option distribution) shown on the question editor. Stats use finished Standard/Practice/Mock exams; Review is excluded (it re-asks the user's own mistakes)
  - `/admin/bildirimler`: question reports (open/resolved/rejected tabs, resolve/reject with note, optionally all reports of the question)
  - `/admin/denemeler`: mock exam templates (sections with category + question count, available published count shown)
  - Destructive actions use `App.ui.confirmDialog`
- Avatars: users upload their own picture on `/profil` (`POST/DELETE /api/me/avatar`); center-cropped square, max 256 px, WebP, `Uploads/Images/Avatars/yyyy/MM`, old file deleted on replace
  - Shown in navbar, profile, league table, user stats and admin user list; without a picture, initials on a color derived from the name (`App.ui.avatarHtml`)
  - Admin can remove any user's picture (`DELETE /api/admin/users/{id}/avatar`); upload size limit = `Upload.MaxImageSizeKb` setting
- Exam screen: remaining time from the API (monotonic local countdown, re-synced every 60 s and on tab focus); each answer saved immediately, saves serialized; clicking the chosen option again clears it; keys A–E / ← →
  - When time runs out the client waits for the server to close the exam (status TimedOut) instead of finishing it itself
- CSP also forbids `style="..."` in markup: dynamic widths use `data-width` + `App.ui.applyWidths`
- League: users without exams in the period are shown without rank/medal
- Access token in localStorage (shared by tabs); refresh serialized across tabs with the Web Locks API (API rotates refresh tokens and detects reuse)
- `<body data-auth="user|admin|anon">`: JS checks session/role before showing content (API enforces anyway); must-change-password users are sent to `/sifre-degistir`
- Theme: applied before first paint (`theme-init.js`), saved to the user via `PUT /api/me/theme`
- Strict CSP (`script-src 'self'`, no inline script/style, no eval); Bootstrap 5.3 + Bootstrap Icons served locally from `wwwroot/lib`
- WebOptimizer bundles/minifies at runtime (`/js/app.js` = `js/core/*.js`, `/css/app.css`), versioned URLs (`?v=hash`)
  - NUglify drops parentheses in `x => ({...})` arrow bodies — avoid that pattern in JS
- Dates shown as sent (Turkey time, no browser time zone conversion)

## Configuration & deployment
- Hosting has no shell/PowerShell: everything must work by uploading files
- Secrets live in `appsettings.Production.json` next to the app (gitignored, `**/appsettings.Production.json`); templates: `appsettings.Production.example.json` in Api and Web
  - Api: `ConnectionStrings:Default`, `Jwt:SigningKey`, `Encryption:Key`, `Seed:*`, `Cors:AllowedOrigins`; Web: `Api:BaseUrl`, `Api:Key` (= Api `Seed:WebApiKey`)
  - Environment defaults to Production when `ASPNETCORE_ENVIRONMENT` is unset, so the file is picked up automatically; `dotnet publish` copies it
  - Development keeps using user-secrets
  - `Encryption:Key` must never change after AI keys are saved; back the file up
- Database schema is created/migrated automatically at startup (DbUp); first admin seeded from `Seed:*` if none exists
  - `Database:AutoInitialize=false` (set in production): startup touches nothing — DB is restored from a `.bak` and later migrations are run by hand
- Publish output is trimmed by `src/Directory.Build.targets`: no satellite language folders, no `.pdb`, no `appsettings.Development.json` / `*.example.json`, native runtimes only for `win-x64` / `win-x86`
  - On shared hosting the DB is usually created from the panel: choose collation `Turkish_100_CI_AS` (Turkish name comparisons rely on it)
- Health checks for host monitoring (no API key, plain-text `Healthy` 200 / `Unhealthy` 503, no details exposed):
  - Api `GET /health`: database answers `SELECT 1` (5 s timeout, result cached 10 s)
  - Web `GET /health`: calls the Api's `/health` (5 s timeout); excluded from the HTML status pages
  - Point the hosting monitor at the Web's `https://<site>/health`

## Dynamic settings
- Values in `dbo.Settings`; definitions (type, min/max, default, label, unit) in code (`SettingDefinitions`) — only defined keys are editable
- `GET/PUT /api/admin/settings` (Admin); PUT takes `{"values":{"Key":"value"}}`, invariant numbers ("0.25"), whole batch validated before saving, one transaction, cache invalidated
- `GET /api/settings/exam` for every user (question count, duration, penalty)
- Changes apply only to exams started afterwards (running exams keep their snapshot)
- Current keys: Exam.QuestionCount (1–100), Exam.DurationMinutes (1–600), Scoring.WrongPenaltyRatio (0–1, 3 decimals), Upload.MaxImageSizeKb (100–9216), Upload.MaxImageWidth (200–4000)

## Date & time
- All timestamps are Turkey local time (Europe/Istanbul, UTC+3), generated in code via `IClock`; the database never generates timestamps
- Hosting server time zone is irrelevant (foreign hosting)
- Columns have no `Utc` suffix (e.g. `CreatedAt`)

## Files & logging
- Stored next to the app executable, organized folders:
  - `Uploads/Images/Questions/{yyyy}/{MM}/{guid}.webp` (images converted to WebP q80, resized to `Upload.MaxImageWidth`)
  - `Logs/` (fallback only)
- Image upload: `POST /api/admin/questions/{id}/image` (multipart `file`), `DELETE .../image`; Admin only
  - Accepted inputs: JPG, PNG, WEBP, GIF, BMP (content-sniffed via SkiaSharp, extension ignored); max `Upload.MaxImageSizeKb`, 40 MP guard, EXIF orientation applied
  - Replacing/removing an image or deleting the question deletes the file
  - Served publicly at `/uploads/...` (only `.webp`, 1-year immutable cache, nosniff, no directory listing); random GUID names
- Serilog writes to `dbo.Logs` via custom batched `SqlServerLogSink` (SqlBulkCopy); on failure the batch goes to `Logs/` files and DB is skipped for 30 s (the stock MSSqlServer sink fails silently, so it is not used)
- Log time is Turkey time (+03:00); properties stored as JSON
- Client errors also land in `dbo.Logs` via `POST /api/client-logs` (anonymous, API key, ≤64 KB, ≤20 entries, 20 req/min per IP — `RateLimiting:ClientLogPermitPerMinute`):
  - Browser: `js/core/00-errors.js` reports uncaught errors / unhandled rejections (≤10 per page, de-duplicated; API errors and extension noise skipped) → `Client "browser" error`
  - Web server: its own Warning+ logs are queued and sent in batches (`Logging/ApiLogging.cs`) → `Client "web" error`; if the API is unreachable they go to `{UI}/Logs/web-yyyyMMdd.txt` (30 days)
- Every failure point logged, correlation id per request, sensitive data masked
