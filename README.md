# MarketGo — Akıllı Mahalle Marketi Yönetim ve Online Sipariş Platformu

Mahalle marketlerinin stok, satış, sipariş ve muhasebe işlerini yönettiği; müşterilerin yakındaki marketten **Gel-Al** veya **eve teslimat** ile sipariş verip online ödediği bir web uygulaması.

**Teknolojiler:** React 19 (Vite) · ASP.NET Core Web API (.NET 10) · Entity Framework Core · MySQL 8 · JWT · iyzico (sandbox) · xUnit

![Ana sayfa](docs/screenshots/01-ana-sayfa.jpg)

## İçindekiler
- [Özellikler](#özellikler)
- [Hızlı başlangıç — Docker](#hızlı-başlangıç--docker)
- [Manuel kurulum](#manuel-kurulum)
- [Deneme akışı](#deneme-akışı)
- [API dokümantasyonu](#api-dokümantasyonu)
- [Testler](#testler)
- [Mimari ve belgeler](#mimari-ve-belgeler)
- [Güvenlik](#güvenlik)
- [Bilinen sınırlamalar](#bilinen-sınırlamalar)

## Özellikler

Üç rol, üç ayrı arayüz:

| Müşteri | Market sahibi | Yönetici |
|---|---|---|
| Market ve ürün arama, kategoriler | Dashboard: ciro, sipariş, kritik stok, 7 günlük grafik, en çok satanlar | Market başvurularını onaylama / reddetme / askıya alma |
| Sepet, **Gel-Al** (online ödeme) ve **eve teslimat** (online / kapıda nakit / kapıda kart) | Ürün yönetimi (görsel, barkod, alış/satış fiyatı, kritik stok) | Kategori yönetimi |
| iyzico ödeme sayfası ile güvenli ödeme | Stok girişi / çıkışı / sayım ve stok hareketleri | Başarısız iadeleri yeniden deneme veya elle kapatma |
| Canlı sipariş takibi ve uygulama içi bildirimler | POS satış ekranı | Yorum moderasyonu ve değişiklik geçmişi |
| En fazla 5 kayıtlı adres, "Mevcut konumumu kullan" | Sipariş akışı: onay → hazırlama → hazır → kurye → teslim | |
| Favori marketler, teslim edilen siparişe puan ve yorum | Çalışma saatleri, geçici kapanış, teslimat ayarları (ücret, min. sepet, yarıçap) | |
| Profil, şifre ve e-posta değişikliği (kodla doğrulama) | **Muhasebe:** cari hesaplar, alış faturası, fatura düzenleme/iptal | |

Öne çıkan teknik noktalar:
- **Market izolasyonu** hem API'de (panel uçları market kimliği almaz, token'dan çözülür) hem veritabanında (bileşik foreign key) sağlanır.
- **Stok tutarlılığı:** atomik koşullu UPDATE, rezervasyon tablosu, CHECK kısıtları — stok eksiye düşemez.
- **Ödeme güvenliği:** kart bilgisi uygulamaya hiç gelmez; ödeme sonucu iyzico'ya sunucudan sorgulanarak doğrulanır.
- **İade outbox deseni:** iade talebi iptal ile aynı transaction'da yazılır, ödeme kuruluşu çağrısı commit'ten sonra yapılır; ödeme başına tek iade.
- **Arka plan servisi:** süresi dolan siparişleri iptal eder, kayıp ödemeleri mutabakat eder, iadeleri işler.

<details>
<summary>Ekran görüntüleri</summary>

| | |
|---|---|
| ![Market detay](docs/screenshots/02-market-detay.jpg) | ![Sepet](docs/screenshots/03-sepet-eve-teslimat.jpg) |
| ![Market paneli](docs/screenshots/05-market-dashboard.jpg) | ![Yönetici](docs/screenshots/06-admin-marketler.jpg) |
| ![Onay penceresi](docs/screenshots/04-onay-penceresi.jpg) | ![API dokümantasyonu](docs/screenshots/07-api-scalar.jpg) |

</details>

## Hızlı başlangıç — Docker

Gereken: [Docker Desktop](https://www.docker.com/products/docker-desktop/).

```powershell
copy .env.example .env      # sonra .env içindeki şifreleri ve JWT_KEY'i değiştirin
docker compose up --build
```

- Arayüz: http://localhost:8080
- API dokümantasyonu (Scalar): http://localhost:5273/scalar
- Yönetici girişi: `.env` dosyasındaki `ADMIN_EMAIL` / `ADMIN_PASSWORD`
- SMTP tanımlı değilse e-posta doğrulama kodları API loguna yazılır: `docker compose logs -f api`

İlk açılışta veritabanı tabloları (migration) otomatik oluşturulur, yönetici hesabı ve kategoriler eklenir.

> Not: Docker dosyaları (`docker-compose.yml`, `backend/MarketGo.API/Dockerfile`, `frontend/Dockerfile`, `frontend/nginx.conf`) Docker kurulu olmayan bir ortamda hazırlandı; bu projede uçtan uca doğrulanan yol aşağıdaki manuel kurulumdur.

## Manuel kurulum

Gerekenler: **.NET 10 SDK**, **Node.js 20+**, **MySQL 8**.

### 1) Veritabanı
MySQL'de bir veritabanı ve kullanıcı oluşturun:
```sql
CREATE DATABASE marketgo CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER 'marketgo_app'@'localhost' IDENTIFIED BY '<GÜÇLÜ-ŞİFRE>';
GRANT ALL PRIVILEGES ON marketgo.* TO 'marketgo_app'@'localhost';
```

### 2) Backend
Gizli ayarlar repoda değil, [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) içinde tutulur:
```powershell
cd backend\MarketGo.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Port=3306;Database=marketgo;User=marketgo_app;Password=<GÜÇLÜ-ŞİFRE>;"
dotnet user-secrets set "Jwt:Key" "<en-az-32-karakterlik-rastgele-metin>"
dotnet user-secrets set "Seed:AdminEmail" "admin@marketgo.local"
dotnet user-secrets set "Seed:AdminPassword" "<en az 8 karakter, 1 rakam, 1 büyük harf>"
dotnet run --launch-profile http
```
API http://localhost:5273 adresinde açılır (sağlık kontrolü: `/api/health`). Geliştirme ortamında açılışta **migration'lar otomatik uygulanır** (ayrıca `dotnet ef` komutu gerekmez), yönetici hesabı ve 12 kategori eklenir.

**İsteğe bağlı — online ödeme (iyzico sandbox).** Gel-Al siparişleri yalnızca online ödemeyle verilebildiği için gereklidir.
[sandbox-merchant.iyzipay.com](https://sandbox-merchant.iyzipay.com) adresinden ücretsiz test hesabı açıp Ayarlar → API anahtarları:
```powershell
dotnet user-secrets set "Iyzico:ApiKey" "<sandbox-api-key>"
dotnet user-secrets set "Iyzico:SecretKey" "<sandbox-secret-key>"
```
Sandbox adresi kullanıldığı sürece tüm ödemeler **TEST** olarak işaretlenir, arayüzde "TEST ÖDEMESİ" rozetiyle gösterilir ve ciroya girmez.
Test kartı: `5528 7900 0000 0008`, ileri bir son kullanma tarihi, CVC `123`.
Anahtar yoksa uygulama çalışır; online ödeme ve Gel-Al kapalı olur, eve teslimatta kapıda ödeme kullanılabilir.

**İsteğe bağlı — e-posta (SMTP).** `Smtp:Host`, `Smtp:Port`, `Smtp:User`, `Smtp:Password`, `Smtp:From` tanımlanmazsa doğrulama kodları API konsoluna yazılır.

### 3) Frontend
```powershell
cd frontend
npm install
npm run dev
```
http://localhost:5173 — `/api` ve `/uploads` istekleri Vite proxy ile API'ye (5273) gider.

## Deneme akışı

Temiz kurulumda veritabanında yalnızca yönetici ve kategoriler vardır; market ve ürünler aşağıdaki akışla oluşturulur:

1. **Market başvurusu:** `/market-kayit` → e-posta kodu (SMTP yoksa API logunda) → market bilgileri ve konum.
2. **Yönetici onayı:** yönetici ile giriş → `/admin` → başvuruyu onayla.
3. **Market hazırlığı:** market sahibi ile giriş → Ürünler → "Yeni ürün" (başlangıç stoğuyla) → Market ayarları → eve teslimatı aç (isteğe bağlı).
4. **Müşteri:** `/kayit` → Profilim → adres ekle → market seç → sepete ekle.
5. **Eve teslimat + kapıda ödeme:** sepet → Eve teslimat → Kapıda nakit → "Siparişi ver".
   Market: Onayla → Hazırlamaya başla → Hazır → Kuryeye verildi → Teslim edildi → stok düşer, satış ve ciro oluşur.
6. **Gel-Al + online ödeme:** sepet → Gel-Al → "Ödemeye geç" → iyzico test kartı → sipariş markete düşer.
   Ödenmiş siparişi iptal edin: tutar otomatik iade edilir ("İade edildi").
7. Teslim edilen siparişe puan/yorum verin; market sayfasında ortalama puan güncellenir.

## API dokümantasyonu

Geliştirme ortamında etkileşimli dokümantasyon: **http://localhost:5273/scalar** (OpenAPI belgesi: `/openapi/v1.json`).
`POST /api/auth/login` yanıtındaki `accessToken` değerini Scalar'daki **Bearer Token** alanına girerek yetkili uçları deneyebilirsiniz.
Uç noktaların özeti: [docs/API.md](docs/API.md).

## Testler

```powershell
cd backend\MarketGo.Tests
dotnet test                          # birim testleri (çalışma saati hesapları)
$env:MARKETGO_IT='1'; dotnet test    # + entegrasyon testleri
```
- **Birim testleri (9):** çalışma saati mantığı — gece yarısını aşan aralıklar, 24 saat açık, kapalı gün, Türkiye saati.
- **Entegrasyon testleri (6):** gerçek API + geliştirme veritabanı (`WebApplicationFactory`). Çalışma saatleri, kapalı markete sipariş engeli, geçici kapanış, favoriler, yorum kuralları ve yetki, ödenmiş siparişin iptalinde anında iade.
  Testler kendi kullanıcı/market verisini oluşturur ve sonunda siler; ödeme kuruluşu yerine sahte bir gateway kullanılır, e-posta gönderilmez. Çalışan API'yi test sırasında durdurmanız önerilir.

## Mimari ve belgeler

- [docs/MIMARI.md](docs/MIMARI.md) — mimari şeması, klasör yapısı, kimlik doğrulama, sipariş durum makinesi, ödeme/iade akışı
- [docs/VERITABANI.md](docs/VERITABANI.md) — ER diyagramı, 32 tablonun açıklaması, tasarım kararları
- [docs/API.md](docs/API.md) — uç nokta özeti
- [PROJECT_PROGRESS.md](PROJECT_PROGRESS.md) — geliştirme günlüğü

## Güvenlik

- JWT access token (15 dk, yalnızca bellekte) + HttpOnly, `SameSite=Strict` refresh cookie; rotasyon ve yeniden kullanım tespiti, veritabanında yalnızca hash.
- Şifre kuralları ve hesap kilitleme (5 hatalı denemede 10 dk), giriş/kayıt/adres uçlarında istek sınırlama.
- Rol bazlı yetkilendirme; tüm iş kuralları sunucuda doğrulanır (arayüzdeki kontroller yalnızca kullanıcı deneyimi içindir).
- Gizli bilgiler repoda tutulmaz: geliştirmede user-secrets, Docker'da `.env` (`.gitignore`'da).
- Yüklenen görsellerin türü uzantıya değil dosya imzasına (magic bytes: JPG/PNG/WEBP) bakılarak doğrulanır, boyut en fazla 2 MB'dir; görseller `X-Content-Type-Options: nosniff` ile sunulur.

## Bilinen sınırlamalar

- Gün başına tek çalışma aralığı; özel gün/tatil takvimi yok.
- SKT/FEFO arayüzü yok (veritabanında parti altyapısı hazır, şu an tek `DEFAULT` parti kullanılır).
- Kısmi iade yok (yalnızca tam iade).
- iyzico webhook yerine arka plan mutabakatı kullanılır (yerel ortamdan webhook alınamadığı için).
- Bir market sahibi yalnızca bir market yönetebilir.
- Frontend için otomatik test yoktur; arayüz akışları tarayıcıda elle doğrulanmıştır.
