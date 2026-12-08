# Sınav Hazırlık (EducationExam)

<img width="1401" height="990" alt="xxx" src="https://github.com/user-attachments/assets/75a67c99-8e0e-40aa-8a50-17d809123da0" />

KPSS ve MSÜ adayları için çevrim içi sınav hazırlık platformu. Kullanıcılar kategori ve zorluk seçerek süreli sınav, pratik ve deneme çözer; yanlışlarını tekrar eder, seri ve rozet kazanır, haftalık/aylık ligde yarışır. Yöneticiler soru bankasını elle, JSON ile veya yapay zekâ ile doldurur.

> Arayüz yalnızca Türkçedir; kod, yorumlar ve API İngilizcedir.

## Özellikler

**Kullanıcı**
- **Sınav** – Seçilen kategori/zorluktan rastgele sorular, sunucu tarafı sayaç, sayfa yenilense de kaldığı yerden devam, süre bitince otomatik kapanış
- **Pratik** – Süresiz; her cevaptan sonra doğrusu ve çözümü anında gösterilir
- **Yanlışlarım** – Son cevabı yanlış/boş olan sorulardan tekrar; doğru yapılan soru listeden düşer
- **Deneme** – Yöneticinin tanımladığı bölümlü (ör. Türkçe 20 + Matematik 20) sınavlar, bölüm bazlı sonuç
- **Sonuç** – Doğru/yanlış/boş, net, puan (4 yanlış 1 doğruyu götürür), soru soru çözümler
- **Lig** – Haftalık, aylık ve tüm zamanlar sıralaması; kullanıcı istatistik sayfaları
- **Seri ve rozetler** – Üst üste gün serisi, çözülen soru ve başarı rozetleri
- **Hatalı soru bildirimi**, profil resmi, açık/koyu tema, klavye kısayolları (A–E, ← →), mobil uyumlu arayüz

**Yönetici**
- Pano: aktif kullanıcı, günlük sınavlar, mod dağılımı, en zor/en kolay sorular
- Soru bankası: taslak → onay → yayın akışı, toplu işlemler, görsel yükleme (WebP'ye dönüştürülür), JSON içe aktarma
- Yapay zekâ ile soru üretimi: Gemini, Groq, OpenRouter; öncelik sırası ve hata durumunda sıradaki sağlayıcıya geçiş
- Soru kalite istatistikleri (doğru oranı, şık dağılımı), soru bildirimleri
- Kategori ağacı, zorluk puanları, deneme şablonları, kullanıcı yönetimi, dinamik ayarlar (soru sayısı, süre, ceza oranı…)

## Teknolojiler

| Katman | |
|---|---|
| Backend | .NET 10, ASP.NET Core Web API, Dapper, FluentValidation, Serilog, JWT |
| Veritabanı | Microsoft SQL Server (DbUp ile sürümlü SQL script'leri) |
| Arayüz | Razor Pages (yalnızca layout) + vanilla JavaScript, Bootstrap 5.3, Bootstrap Icons |
| Proxy | YARP – tarayıcı yalnızca Web sitesiyle konuşur, API anahtarı sunucu tarafında eklenir |
| Diğer | SkiaSharp (görsel işleme), WebOptimizer (bundle/minify), xUnit |

## Mimari

```
src/
  EducationExam.Domain           Varlıklar, enum'lar, sabitler (bağımlılıksız)
  EducationExam.Application      Servisler, DTO'lar, doğrulayıcılar, iş kuralları
  EducationExam.Infrastructure   Dapper repository'leri, JWT, şifreleme, AI sağlayıcıları, görsel işleme
  EducationExam.Api              Controller'lar, kimlik doğrulama, API key, rate limiting, loglama
  EducationExam.Web              Arayüz kabuğu + /api ve /uploads için YARP proxy
database/Migrations/             Sürümlü SQL script'leri (0001…)
tests/EducationExam.Tests        Birim testleri
docs/                            Proje spesifikasyonu, test raporu, soru içe aktarma şablonu
```

Tüm iş kuralları API ve veritabanındadır; arayüz JavaScript'i yalnızca kullanıcı deneyimi içindir (ileride mobil istemci aynı API'yi kullanacak).

## Güvenlik

- JWT access token (45 dk) + HttpOnly/Secure/SameSite=Strict çerezde döndürülen refresh token; yeniden kullanım tespitinde tüm oturumlar kapatılır
- İstemci başına `X-Api-Key`, kullanıcı/IP bazlı rate limiting, 5 hatalı girişte 15 dk kilit
- Şifreler hash'li, AI API anahtarları AES-256-GCM ile şifreli saklanır
- Sıkı CSP (inline script/style yok), HSTS, güvenlik header'ları, özel hata sayfaları
- Secret'lar repoda yok: geliştirmede `dotnet user-secrets`, sunucuda git'e girmeyen `appsettings.Production.json`

## Yerel kurulum

**Gereksinimler:** .NET 10 SDK, SQL Server (collation `Turkish_100_CI_AS` önerilir)

1. API secret'larını tanımlayın:

   ```powershell
   cd src/EducationExam.Api
   dotnet user-secrets set "ConnectionStrings:Default" "Server=.;Database=EducationExam;Trusted_Connection=True;TrustServerCertificate=True"
   dotnet user-secrets set "Jwt:SigningKey" "<base64, en az 32 byte>"
   dotnet user-secrets set "Encryption:Key" "<base64, 32 byte>"
   dotnet user-secrets set "Seed:AdminUserName" "admin"
   dotnet user-secrets set "Seed:AdminPassword" "<ilk admin şifresi>"
   dotnet user-secrets set "Seed:WebApiKey" "<rastgele anahtar>"
   ```

   32 byte'lık anahtar üretmek için: `$b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)`

2. Web tarafına aynı API anahtarını verin:

   ```powershell
   cd src/EducationExam.Web
   dotnet user-secrets set "Api:Key" "<Seed:WebApiKey ile aynı>"
   ```

3. Çalıştırın (iki ayrı terminalde):

   ```powershell
   dotnet run --project src/EducationExam.Api --launch-profile http   # http://localhost:5243
   dotnet run --project src/EducationExam.Web --launch-profile http   # http://localhost:5242
   ```

   Geliştirme ortamında API açılışta veritabanını oluşturur, migration'ları uygular ve ilk admin kullanıcısını ekler. Tarayıcıda `http://localhost:5242` adresini açıp admin ile giriş yapın.

## Testler

```powershell
dotnet test
```

Güvenlik ve uçtan uca test sonuçları: [docs/TEST_REPORT.md](docs/TEST_REPORT.md)

## Yayına alma

```powershell
dotnet publish src/EducationExam.Api -c Release -o publish/API
dotnet publish src/EducationExam.Web -c Release -o publish/UI
```

- Publish çıktısı `src/Directory.Build.targets` ile sadeleştirilir: dil klasörleri, `.pdb`, geliştirme ayarları ve Windows dışı native dosyalar çıkarılır.
- Her iki klasöre `appsettings.Production.json` konur (şablon: `appsettings.Production.example.json`). Bu dosya git'e girmez.
- Üretimde `"Database": { "AutoInitialize": false }` ile uygulama açılışta veritabanına dokunmaz; veritabanı `.bak` ile yüklenir, sonraki migration'lar elle çalıştırılır.
- `Encryption:Key` kayıtlı AI anahtarları varken değiştirilmemelidir.
- İzleme: `GET /health` (Web ve API) → `Healthy` (200) / `Unhealthy` (503).
- Hatalar (API, Web sunucusu ve tarayıcı) `dbo.Logs` tablosuna yazılır; veritabanına ulaşılamazsa `Logs/` klasörüne düşer.

## Dokümantasyon

- [docs/PROJECT_SPEC.md](docs/PROJECT_SPEC.md) – ayrıntılı iş kuralları, endpoint'ler ve tasarım kararları
- [docs/question-import-template.json](docs/question-import-template.json) – toplu soru içe aktarma şablonu
