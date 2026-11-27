# Veritabanı Tasarımı

MySQL 8, EF Core (code-first) ile yönetilir. Şema 6 migration ile oluşur (`backend/MarketGo.API/Migrations`).
Toplam **32 tablo**: 31 uygulama tablosu + EF'nin `__EFMigrationsHistory` tablosu.

> Diyagram, çalışan veritabanındaki gerçek foreign key'lerden (`information_schema.KEY_COLUMN_USAGE`) çıkarılmıştır.
> GitHub ve VS Code Mermaid diyagramlarını doğrudan çizer.

## ER diyagramı (çekirdek iş tabloları)

```mermaid
erDiagram
    Users ||--o{ Markets : "sahibi (OwnerUserId)"
    Users ||--o{ Addresses : "kayıtlı adres (en fazla 5)"
    Users ||--o{ Orders : "müşteri"
    Users ||--o{ Favorites : ""
    Users ||--o{ Notifications : ""
    Users ||--o{ RefreshTokens : ""

    Markets ||--o{ MarketWorkingHours : "gün başına 1 aralık"
    Markets ||--o{ MarketProducts : "kendi kataloğu"
    Markets ||--o{ Favorites : ""
    Markets ||--o{ Orders : ""
    Markets ||--o{ Sales : ""
    Markets ||--o{ CariAccounts : ""
    Categories ||--o{ MarketProducts : ""

    MarketProducts ||--o{ StockBatches : "parti (varsayılan: DEFAULT)"
    StockBatches ||--o{ StockMovements : "her stok değişimi"
    StockBatches ||--o{ StockReservations : "onaylı sipariş rezervi"

    Orders ||--|{ OrderItems : ""
    Orders ||--o{ OrderStatusHistory : "durum geçmişi"
    Orders ||--o{ OrderPayments : "ödeme denemeleri"
    OrderPayments ||--o| PaymentRefunds : "en fazla 1 tam iade"
    OrderItems ||--o{ StockReservations : ""
    Orders ||--o| Reviews : "teslim edilen siparişe 1 yorum"
    Reviews ||--o{ ReviewAudits : "her değişiklik"
    Orders ||--o| Sales : "teslimde online satış"

    Sales ||--|{ SaleItems : ""
    CariAccounts ||--o{ CariMovements : "tahsilat/ödeme/borç/alacak"
    CariAccounts ||--o{ Purchases : "alış faturası"
    Purchases ||--|{ PurchaseItems : ""

    Users {
        bigint Id PK
        string FullName
        string Email
        string PhoneNumber
        bool IsActive
    }
    Markets {
        bigint Id PK
        bigint OwnerUserId FK
        string Name
        string City
        string District
        decimal Latitude
        decimal Longitude
        enum Status "Pending|Approved|Rejected|Suspended"
        bool IsAcceptingOrders
        bool HomeDeliveryEnabled
        decimal DeliveryFee
        decimal DeliveryRadiusKm
    }
    MarketProducts {
        bigint Id PK
        bigint MarketId FK
        bigint CategoryId FK
        string Barcode "market içinde UNIQUE"
        string Name
        enum Unit "Piece|Kilogram"
        decimal SalePrice
        decimal PurchasePrice
        decimal CriticalStockLevel
    }
    StockBatches {
        bigint Id PK
        bigint MarketProductId FK
        string BatchCode
        date ExpiryDate
        decimal OnHandQuantity
        decimal ReservedQuantity
    }
    Orders {
        bigint Id PK
        string OrderNumber "MG-yyyyMMdd-000001"
        bigint MarketId FK
        bigint CustomerUserId FK
        enum OrderType "Pickup|HomeDelivery"
        enum Status "AwaitingPayment..Delivered"
        enum PaymentOption "Online|CashOnDelivery|CardOnDelivery"
        enum PaymentStatus "Unpaid|Paid|Refunding|Refunded"
        decimal SubTotal
        decimal DeliveryFee
        decimal TotalAmount
        string DeliveryAddressLine "adresin KOPYASI"
    }
    OrderPayments {
        bigint Id PK
        bigint OrderId FK
        enum Provider "Iyzico|Manual"
        enum Status "Initiated|Succeeded|Failed|Expired|Refunded"
        decimal Amount
        bool IsTest "sandbox ödemesi"
        string ProviderTransactionId
    }
    PaymentRefunds {
        bigint Id PK
        bigint PaymentId FK "UNIQUE"
        bigint OrderId FK
        enum Status "Pending|Processing|Succeeded|Failed"
        int Attempts
        datetime NextAttemptAt
    }
    Reviews {
        bigint Id PK
        bigint OrderId FK "UNIQUE"
        int Rating "CHECK 1-5"
        string Comment "en fazla 500"
        bool IsVisible
    }
    Sales {
        bigint Id PK
        bigint MarketId FK
        enum Source "Pos|Online"
        bigint OrderId FK
        decimal TotalAmount
        bool IsTestPayment
        datetime DeletedAt "fatura iptali"
    }
    CariAccounts {
        bigint Id PK
        bigint MarketId FK
        string Name
        enum Type "Supplier|Customer|Both"
    }
```

Identity tabloları (ASP.NET Core Identity): `Users`, `Roles`, `UserRoles`, `UserClaims`, `UserLogins`, `UserTokens`, `RoleClaims`.

## Tablolar

| Grup | Tablo | Açıklama |
|---|---|---|
| Kimlik | Users, Roles, UserRoles, UserClaims, UserLogins, UserTokens, RoleClaims | ASP.NET Core Identity. Roller: Admin, MarketOwner, Customer |
| Kimlik | RefreshTokens | Yenileme token'ları — yalnızca **hash** saklanır, rotasyon ve yeniden kullanım tespiti |
| Market | Markets | Market başvurusu/profili, teslimat ayarları, geçici kapanış |
| Market | MarketWorkingHours | Haftalık çalışma saatleri (gün başına tek aralık, gece yarısını aşabilir) |
| Katalog | Categories | Admin tarafından yönetilen ortak kategoriler |
| Katalog | MarketProducts | Her marketin kendi ürünleri (fiyat, birim, kritik stok) |
| Stok | StockBatches | Ürün partileri — fiziksel ve rezerve miktar (SKT/FEFO altyapısı) |
| Stok | StockReservations | Onaylanan siparişin rezerve ettiği stok; teslimde düşülür, iptalde serbest kalır |
| Stok | StockMovements | Her stok değişiminin denetim kaydı (giriş, çıkış, sayım, satış, sipariş, alış) |
| Sipariş | Orders | Sipariş başlığı; teslimat adresi ve müşteri bilgisi **kopya** olarak tutulur |
| Sipariş | OrderItems | Sipariş satırları (ürün adı/fiyatı sipariş anındaki hâliyle) |
| Sipariş | OrderStatusHistory | Durum geçişleri: kim, ne zaman, neden |
| Ödeme | OrderPayments | Ödeme denemeleri (iyzico veya kapıda) |
| Ödeme | PaymentRefunds | İade kuyruğu (outbox) |
| Satış | Sales, SaleItems | POS satışları ve teslim edilen online siparişler |
| Muhasebe | CariAccounts, CariMovements | Tedarikçi/müşteri cari hesapları ve hareketleri |
| Muhasebe | Purchases, PurchaseItems | Alış faturaları (stok girişi + cari borç) |
| Etkileşim | Addresses | Müşteri adresleri (en fazla 5, biri varsayılan) |
| Etkileşim | Favorites | Favori marketler — (UserId, MarketId) UNIQUE |
| Etkileşim | Reviews, ReviewAudits | Yorum/puan ve her değişikliğin denetim kaydı |
| Etkileşim | Notifications | Uygulama içi bildirimler (+ isteğe bağlı e-posta kopyası) |

## Tasarım kararları

- **Market izolasyonu veritabanı seviyesinde:** Market'e ait alt tablolar bileşik foreign key kullanır.
  Örneğin `OrderItems (OrderId, MarketId) → Orders (Id, MarketId)` ve `OrderItems (MarketProductId, MarketId) → MarketProducts (Id, MarketId)`.
  Böylece bir siparişe **başka bir marketin ürünü** eklenmesi uygulama hatası olsa bile veritabanı tarafından reddedilir.
  Aynı yapı `SaleItems`, `PurchaseItems`, `StockBatches`, `StockMovements`, `StockReservations`, `Reviews` ve `CariMovements` için de geçerlidir.
- **Anlık görüntü (snapshot):** Siparişte ürün adı, birim fiyat, müşteri adı/telefonu ve teslimat adresi kopyalanır.
  Ürün veya adres sonradan değişse/silinse de geçmiş siparişler ve faturalar değişmez.
- **Yumuşak silme:** Fatura iptali (`Sales.DeletedAt`, `Purchases.DeletedAt`), yorum silme (`Reviews.DeletedAt`) ve cari silme (`IsDeleted`) fiziksel silme yapmaz; raporlar bu kayıtları dışarıda bırakır.
- **Benzersizlik kuralları:** ödeme başına tek iade (`PaymentRefunds.PaymentId`), sipariş başına tek yorum (`Reviews.OrderId`),
  kullanıcı-market başına tek favori, market içinde barkod; barkodsuz ürün tekrarı oluşturulmuş sütun + UNIQUE index ile engellenir.
- **CHECK kısıtları:** iş kuralları veritabanında da korunur — `OnHandQuantity >= 0`, `ReservedQuantity <= OnHandQuantity`,
  `SalePrice > 0`, barkod `^[0-9]{8,14}$`, puan 1–5, koordinat aralıkları, `(PaymentStatus = 'Unpaid') = (PaidAt IS NULL)` gibi.
- **Tekrarlanan istek koruması (idempotency):** `Orders (CustomerUserId, ClientRequestId)` UNIQUE — ağ hatasıyla iki kez gönderilen
  "Siparişi ver" isteği ikinci bir sipariş oluşturmaz.
- **Eşzamanlılık:** Stok düşümü/rezervasyonu koşullu atomik `UPDATE` ile yapılır (stok eksiye düşemez); deadlock'ta işlem yeniden denenir.
- **Test ödemeleri ayrılır:** iyzico sandbox ödemeleri `IsTest`/`IsTestPayment` ile işaretlenir ve ciro/kâr raporlarına girmez.
