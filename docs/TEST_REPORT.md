# Test Report — 2026-12-08

Black-box tests ran against a separate API instance (port 5299) and a separate database (`EducationExam_Test`). The development database was not touched.

## 1. Security and logic: 145/145 passed

| Area | What was tested |
|---|---|
| API key | Missing key and wrong key return 401. An untrusted (mobile) key cannot spoof its IP with X-Forwarded-For. |
| JWT | Each of these returns 401: tampered signature, `role=Admin` written into the payload, `alg=none`, expired token, HS512 instead of HS256, wrong issuer, wrong audience, wrong key, stale or missing security stamp. |
| Authorization | 8 admin endpoints return 403 to a normal user. Reading another user's exam list returns 403. A user who must change their password is blocked everywhere except `/me`. |
| IDOR | Another user cannot read, answer or finish someone else's exam (404). An admin cannot read a running exam (403) but can read a finished one. |
| Sessions | Deactivating a user or removing their admin role takes effect on the old token immediately. Refresh tokens rotate, and reusing an old refresh token revokes the whole token family. 5 parallel refreshes with the same token give at most one success. Logout revokes the token. |
| Login | Unknown user and wrong password give the same status, the same message and similar response times. The limit of 10 attempts per minute per IP gives 429. The lockout holds both sequentially and in parallel. |
| Rate limit | More than 120 requests per minute per user gives 429 with a Retry-After header. |
| Exam logic | 6 parallel starts create exactly one exam. 20 parallel answer saves all succeed. 5 parallel finishes return the same score. Net (8.75) and score match the 0.25 penalty. Answering after finishing gives 409. After the time runs out the exam closes as TimedOut and keeps the answers given. Too few questions, an unknown category or difficulty, and an inactive category are each rejected. The running-exam JSON contains no correct answers or explanations. |
| Injection | `' OR 1=1--`, `%`, `_`, `[`, `DROP TABLE`, 5000 characters and emoji in searches: no 500 errors, and `%` is treated literally. XSS content is stored only as JSON and is escaped in the UI. |
| Input | Malformed JSON gives 400. Wrong content type gives 415. A 40 MB body gives 413. An invalid enum value gives 400. |
| Uploads | PHP or text disguised as PNG, HTML, SVG, a 12 MB file and a 60000×60000 decompression-bomb header are all rejected. A valid PNG is re-encoded to WebP and served with `nosniff`. Path traversal and requests for non-WebP files, `appsettings` or `.dll` under `/uploads` are not served. |
| Headers/CORS | `nosniff`, `Referrer-Policy` and `X-Frame-Options` are present, and no `Server` header is sent. A foreign origin gets no CORS headers. The refresh cookie is HttpOnly, SameSite=Strict and limited to `/api/auth`. |

## 2. Findings and fixes

| # | Severity | Finding | Fix |
|---|---|---|---|
| 1 | **High** | Lockout race: 30 parallel wrong passwords left FailedLoginCount at 2 and the account was never locked, so the brute-force limit could be bypassed (read-modify-write). | The attempt is counted atomically (`FailedLoginCount + 1 OUTPUT`) **before** the password check. Over the limit, the account is locked without checking the password. Result: 4×401 and 26×423. |
| 2 | Low | A body over the 10 MB limit returned **500** and an ERR log entry. | `BadHttpRequestException` now returns its own status code (413/400) and logs at warning level. |
| 3 | Performance | The question-draw query checked "seen before" separately for every candidate question: 31 ms and 11k logical reads. | The user's seen questions are collected once (CTE plus LEFT JOIN): **2 ms and 253 reads**. |

## 3. Performance (300 users, 5065 questions, 18003 exams, 360k answer rows)

Sequential requests, warm, p50 / p95:

| Endpoint | p50 | p95 |
|---|---|---|
| League (weekly, monthly, all-time; 30 s cache) | 1.3 ms | 1.5–2.9 ms |
| League uncached, SQL only | 5 ms | – |
| User statistics | 4.1 ms | 5.1 ms |
| Exam list | 1.4 ms | 1.9 ms |
| Admin question list | 1.7 ms | 3.1 ms |
| Admin question search (`LIKE %x%`) | 79 ms | 85 ms |

Load test: 100 users at once ran login → start → 20 answers → finish → result → league. That was **2500 requests in 2.9 s (871 req/s) with 0 errors**.
- Save answer: p50 1.1 ms. Finish: p50 3.1 ms.
- Login: p50 1.6 s, because 100 PBKDF2 hashes (210k iterations) ran on the CPU at the same moment. This is intentional, but it may be slower on a weak hosting CPU.
- 300 parallel league reads: p95 39 ms, 0 errors.

## 4. Follow-up fixes (same day)

- **Classroom NAT:** login limit raised from 10 to **30 per minute per IP**. Refresh moved to its own policy (**120 per minute per IP**), so filling the login limit no longer blocks refresh. Per-account brute force is still stopped by the 5-attempt lockout. Verified: 30 logins pass, the 31st gets 429, and refresh is unaffected.
- **League paging:** the API now returns **one page** of the league (`page`, `pageSize` default 50, max 100) plus `me` (the caller's own row), `totalCount` and `activeCount`. The league page has paging, and the home page requests `pageSize=1`. Verified with 306 users: 7 pages, and the user's own row (89th) appears under "…" on page 1 and highlighted on page 2.
- Still open: admin question search scans with `LIKE`, which is fine up to about 20k questions. Full-text search can be considered later.