# Mimari

## Genel bakış

```mermaid
flowchart LR
    subgraph Tarayici["Tarayıcı"]
        SPA["React 19 SPA<br/>(Vite, React Router, Bootstrap)"]
    end
    subgraph Sunucu["ASP.NET Core 10 Web API"]
        C["Controller'lar<br/>/api/auth · /api/shop · /api/panel · /api/admin · /api/me"]
        S["Servis katmanı<br/>Order · Stock · Payment · Catalog · Accounting · Review ..."]
        BG["Arka plan servisi<br/>(OrderMaintenanceService, 30 sn)"]
        EF["EF Core + Identity"]
    end
    DB[("MySQL 8<br/>32 tablo")]
    IYZ["iyzico<br/>(ödeme / iade)"]
    OSM["OpenStreetMap Nominatim<br/>(adres bulma)"]
    SMTP["SMTP<br/>(isteğe bağlı)"]

    SPA -- "JSON / JWT<br/>/api (Vite proxy veya nginx)" --> C
    C --> S --> EF --> DB
    BG --> S
    S -- "ödeme sayfası, sorgu, iade" --> IYZ
    IYZ -- "ödeme dönüşü (callback)" --> C
    S --> OSM
    S --> SMTP
```

- **Tek origin:** Geliştirmede Vite, Docker'da nginx `/api` ve `/uploads` isteklerini API'ye yönlendirir. Böylece CORS sorunu yaşanmaz ve refresh cookie `SameSite=Strict` kalabilir.
- **Katmanlar:** Controller'lar ince tutulur (yetki + istek/yanıt). İş kuralları servislerde, veri kuralları (UNIQUE/CHECK/bileşik FK) veritabanındadır.

## Klasör yapısı

```
backend/
  MarketGo.API/
    Controllers/   Auth, Shop+Admin, Panel, Accounting, Engagement, Account
    Services/      OrderService, StockService, PaymentService, PaymentGateway (iyzico), CatalogServices,
                   AccountingServices, FavoriteReviewServices, MarketHoursService, NotificationService,
                   AddressService, GeoService, OrderMaintenanceService (arka plan), ...
    Entities/      EF Core varlıkları ve enum'lar
    DTOs/          İstek/yanıt modelleri (doğrulama attribute'larıyla)
    Data/          AppDbContext (indeks, CHECK, bileşik FK), DbSeeder
    Migrations/    6 migration
    Common/        Hata yönetimi, transaction çalıştırıcı, OpenAPI ayarı, yardımcılar
  MarketGo.Tests/  xUnit — birim (çalışma saatleri) + entegrasyon (gerçek API + MySQL)
frontend/
  src/
    api/http.js    Axios örneği: token ekleme, 401'de tek seferlik refresh
    context/       Auth, Cart, Location, Toast, Confirm
    layouts/       Müşteri, Market paneli, Admin yerleşimleri
    pages/         auth · customer · market · admin
    components/    Ortak UI (Modal, rozetler, kartlar)
docs/              Bu belgeler ve ekran görüntüleri
```

## Kimlik doğrulama

```mermaid
sequenceDiagram
    participant U as Tarayıcı
    participant A as API
    participant D as MySQL
    U->>A: POST /api/auth/login (e-posta, şifre)
    A->>D: Şifre doğrula (Identity, 5 hatada 10 dk kilit)
    A->>D: RefreshToken kaydet (yalnızca SHA-256 hash)
    A-->>U: accessToken (JWT, 15 dk, bellekte) + refresh cookie (HttpOnly)
    U->>A: İstekler — Authorization: Bearer <accessToken>
    Note over U,A: 401 alınırsa
    U->>A: POST /api/auth/refresh (cookie)
    A->>D: Eski token iptal, yenisi üretilir (rotasyon)
    A-->>U: Yeni accessToken + yeni cookie
    Note over A,D: İptal edilmiş bir refresh token tekrar kullanılırsa<br/>tüm oturumlar kapatılır (token hırsızlığı tespiti)
```

- Rol bazlı yetki: `[Authorize(Roles = ...)]`. Arayüzdeki rol kontrolü yalnızca kullanıcı deneyimi içindir.
- `/api/panel/*` uçları `marketId` **almaz**: market, token'daki kullanıcıdan veritabanında bulunur. Bir market sahibi başka marketin verisine erişemez.
- Giriş, kayıt ve adres bulma uçlarında istek sınırı (rate limiting) vardır.

## Sipariş durum makinesi

```mermaid
stateDiagram-v2
    [*] --> AwaitingPayment: Gel-Al / online ödeme
    [*] --> Pending: kapıda ödeme
    AwaitingPayment --> Pending: ödeme doğrulandı
    AwaitingPayment --> Cancelled: 30 dk içinde ödenmedi
    Pending --> Approved: market onayladı (stok rezerve)
    Pending --> Rejected: market reddetti
    Pending --> Cancelled: müşteri iptali / onay süresi doldu
    Approved --> Preparing
    Preparing --> Ready
    Ready --> Delivered: Gel-Al — müşteri teslim aldı
    Ready --> OutForDelivery: eve teslimat — kuryeye verildi
    OutForDelivery --> Delivered: teslim edildi (stok düşer, satış oluşur)
    Approved --> Cancelled
    Preparing --> Cancelled
    Ready --> Cancelled
    OutForDelivery --> Cancelled
    Delivered --> [*]
    Rejected --> [*]
    Cancelled --> [*]
```

Her geçiş `OrderStatusHistory` tablosuna yazılır ve müşteriye bildirim gönderilir. Online ödenmiş bir sipariş reddedilir veya iptal edilirse iade otomatik başlar.

## Ödeme ve iade

```mermaid
sequenceDiagram
    participant U as Müşteri
    participant A as API
    participant I as iyzico
    U->>A: POST /api/shop/orders/{id}/pay
    A->>I: Ödeme formu başlat
    I-->>A: Ödeme sayfası adresi
    A-->>U: Yönlendir (kart bilgisi MarketGo'ya hiç gelmez)
    U->>I: Kart bilgileri
    I->>A: Callback (token)
    A->>I: Sunucudan sonucu sorgula (tarayıcı verisine güvenilmez)
    A->>A: Tutar ve sepet no doğrula → sipariş Pending
    Note over A: İptal/red durumunda
    A->>A: Aynı transaction'da PaymentRefund (Pending) yaz — outbox
    A->>I: Commit sonrası iade isteği
    I-->>A: Sonuç → Succeeded / tekrar dene / yöneticiye düş
```

- Sonucu belirsiz kalan iade otomatik tekrarlanmaz (çift iade riski), yöneticinin "İadeler" ekranına düşer.
- Dönüşü kaybolan ödemeler arka planda iyzico'dan sorgulanır (mutabakat). Sipariş kapandıktan sonra gelen veya mükerrer ödeme otomatik iade edilir.

## Arka plan işleri

`OrderMaintenanceService` 30 saniyede bir sırayla çalıştırır:
1. Onay süresi dolan siparişleri ve 30 dk içinde ödenmeyenleri iptal eder (rezerve stok serbest kalır).
2. Ödeme mutabakatı yapar.
3. Bekleyen iadeleri işler; 10 dk'dan uzun süre "Processing"te kalan iadeyi yöneticiye düşürür.
4. Bildirimlerin e-posta kopyalarını gönderir (SMTP tanımlıysa).

## Hata yönetimi

`GlobalExceptionHandler` tüm hataları RFC 7807 **ProblemDetails** biçiminde döndürür. İş kuralı hataları `BusinessException` ile uygun HTTP koduyla (400/403/404/409/502) ve Türkçe mesajla döner; arayüz bu mesajı doğrudan gösterir.
