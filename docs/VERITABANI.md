# Veritabanı Tasarımı

MySQL 8, EF Core (code-first) ile yönetilir. Şema 6 migration ile oluşur (`backend/MarketGo.API/Migrations`).
Toplam **32 tablo**: 31 uygulama tablosu + EF'nin `__EFMigrationsHistory` tablosu.

> Diyagram EF Core model özetinden (`Migrations/AppDbContextModelSnapshot.cs`) çıkarılmıştır: 31 tablonun tamamı, tüm sütunları
> (351) ve 45 foreign key ilişkisi. `PK` birincil anahtar, `FK` yabancı anahtar, `UK` tek sütunlu benzersiz alan.
> İlişki etiketleri foreign key sütunlarıdır; birden fazla sütun varsa bileşik foreign key'dir (market izolasyonu, aşağıya bakın).
> GitHub'da diyagramın sağ üstündeki düğmelerle yakınlaştırıp tam ekran açabilirsiniz.

## ER diyagramı (31 tablonun tamamı)

```mermaid
erDiagram
    Roles ||--o{ UserRoles : "RoleId"
    Users ||--o{ UserRoles : "UserId"
    Users ||--o{ UserClaims : "UserId"
    Users ||--o{ UserLogins : "UserId"
    Users ||--o{ UserTokens : "UserId"
    Roles ||--o{ RoleClaims : "RoleId"
    Users ||--o{ RefreshTokens : "UserId"
    Users ||--o| Markets : "OwnerUserId"
    Markets ||--o{ MarketWorkingHours : "MarketId"
    Categories ||--o{ MarketProducts : "CategoryId"
    Markets ||--o{ MarketProducts : "MarketId"
    MarketProducts ||--o{ StockBatches : "MarketProductId, MarketId"
    OrderItems ||--o{ StockReservations : "OrderItemId, MarketProductId, MarketId"
    StockBatches ||--o{ StockReservations : "StockBatchId, MarketProductId, MarketId"
    Orders |o--o{ StockMovements : "OrderId"
    Purchases |o--o{ StockMovements : "PurchaseId"
    Sales |o--o{ StockMovements : "SaleId"
    StockReservations |o--o| StockMovements : "StockReservationId"
    StockBatches ||--o{ StockMovements : "StockBatchId, MarketProductId, MarketId"
    Users ||--o{ Orders : "CustomerUserId"
    Markets ||--o{ Orders : "MarketId"
    MarketProducts ||--o{ OrderItems : "MarketProductId, MarketId"
    Orders ||--o{ OrderItems : "OrderId, MarketId"
    Orders ||--o{ OrderStatusHistory : "OrderId"
    Orders ||--o{ OrderPayments : "OrderId, MarketId"
    Orders ||--o{ PaymentRefunds : "OrderId"
    OrderPayments ||--o| PaymentRefunds : "PaymentId"
    Users ||--o{ Sales : "CreatedByUserId"
    Markets ||--o{ Sales : "MarketId"
    Orders |o--o| Sales : "OrderId"
    MarketProducts ||--o{ SaleItems : "MarketProductId, MarketId"
    Sales ||--o{ SaleItems : "SaleId, MarketId"
    Markets ||--o{ CariAccounts : "MarketId"
    Purchases |o--o{ CariMovements : "PurchaseId"
    CariAccounts ||--o{ CariMovements : "CariAccountId, MarketId"
    Users ||--o{ Purchases : "CreatedByUserId"
    CariAccounts ||--o{ Purchases : "CariAccountId, MarketId"
    MarketProducts ||--o{ PurchaseItems : "MarketProductId, MarketId"
    Purchases ||--o{ PurchaseItems : "PurchaseId, MarketId"
    Users ||--o{ Addresses : "UserId"
    Markets ||--o{ Favorites : "MarketId"
    Users ||--o{ Favorites : "UserId"
    Orders ||--o| Reviews : "OrderId, MarketId, CustomerUserId"
    Reviews ||--o{ ReviewAudits : "ReviewId"
    Users ||--o{ Notifications : "UserId"

    Users {
        bigint Id PK
        int AccessFailedCount
        text ConcurrencyStamp
        datetime CreatedAt
        varchar Email
        bool EmailConfirmed
        varchar FullName
        bool IsActive
        bool LockoutEnabled
        datetime LockoutEnd
        varchar NormalizedEmail
        varchar NormalizedUserName UK
        text PasswordHash
        text PhoneNumber
        bool PhoneNumberConfirmed
        text SecurityStamp
        bool TwoFactorEnabled
        varchar UserName
    }
    Roles {
        bigint Id PK
        text ConcurrencyStamp
        varchar Name
        varchar NormalizedName UK
    }
    UserRoles {
        bigint UserId PK, FK
        bigint RoleId PK, FK
    }
    UserClaims {
        int Id PK
        text ClaimType
        text ClaimValue
        bigint UserId FK
    }
    UserLogins {
        varchar LoginProvider PK
        varchar ProviderKey PK
        text ProviderDisplayName
        bigint UserId FK
    }
    UserTokens {
        bigint UserId PK, FK
        varchar LoginProvider PK
        varchar Name PK
        text Value
    }
    RoleClaims {
        int Id PK
        text ClaimType
        text ClaimValue
        bigint RoleId FK
    }
    RefreshTokens {
        bigint Id PK
        datetime CreatedAt
        varchar CreatedByIp
        datetime ExpiresAt
        bigint ReplacedByTokenId
        datetime RevokedAt
        varchar RevokedReason
        varchar TokenHash UK
        bigint UserId FK
    }
    Markets {
        bigint Id PK
        varchar AddressLine
        varchar City
        datetime CreatedAt
        decimal DeliveryFee
        decimal DeliveryRadiusKm
        varchar Description
        varchar District
        bool HomeDeliveryEnabled
        varchar ImageUrl
        bool IsAcceptingOrders
        bool IsTemporarilyClosed
        decimal Latitude
        decimal Longitude
        decimal MinDeliveryOrderAmount
        varchar Name
        bigint OwnerUserId FK, UK
        int PendingOrderTimeoutMinutes
        varchar Phone
        bool PickupEnabled
        varchar RejectionReason
        datetime ReviewedAt
        bigint ReviewedByUserId
        enum Status "Pending|Approved|Rejected|Suspended"
        datetime TemporarilyClosedUntil
        datetime UpdatedAt
    }
    MarketWorkingHours {
        bigint Id PK
        time CloseTime
        int DayOfWeek
        bool IsClosed
        bigint MarketId FK
        time OpenTime
    }
    Categories {
        bigint Id PK
        bool IsActive
        varchar Name UK
        int SortOrder
    }
    MarketProducts {
        bigint Id PK
        varchar Barcode "market içinde UNIQUE"
        varchar BrandName
        bigint CategoryId FK
        datetime CreatedAt
        decimal CriticalStockLevel
        varchar Description
        varchar ImageUrl
        bool IsActive
        bool IsAvailableForOnlineOrder
        bigint MarketId FK
        varchar Name
        varchar NormalizedName
        decimal PurchasePrice
        decimal SalePrice
        enum Unit "Piece|Kilogram"
        datetime UpdatedAt
    }
    StockBatches {
        bigint Id PK
        varchar BatchCode
        datetime CreatedAt
        date ExpiryDate
        bool IsActive
        bigint MarketId FK
        bigint MarketProductId FK
        decimal OnHandQuantity
        decimal ReservedQuantity
        datetime UpdatedAt
    }
    StockReservations {
        bigint Id PK
        datetime CreatedAt
        bigint MarketId FK
        bigint MarketProductId FK
        bigint OrderItemId FK
        decimal Quantity
        varchar ReleaseReason
        datetime ResolvedAt
        varchar Status
        bigint StockBatchId FK
    }
    StockMovements {
        bigint Id PK
        datetime CreatedAt
        bigint CreatedByUserId
        bigint MarketId FK
        bigint MarketProductId FK
        varchar MovementType
        decimal OnHandAfter
        bigint OrderId FK
        bigint PurchaseId FK
        decimal QuantityChange
        varchar Reason
        bigint SaleId FK
        bigint StockBatchId FK
        bigint StockReservationId FK, UK
    }
    Orders {
        bigint Id PK
        datetime ApprovedAt
        varchar CancellationReason
        datetime CancelledAt
        varchar CancelledBy
        varchar ClientRequestId
        varchar CourierName
        datetime CreatedAt
        varchar CustomerNameSnapshot
        varchar CustomerNote
        varchar CustomerPhoneSnapshot
        bigint CustomerUserId FK
        datetime DeliveredAt
        bigint DeliveryAddressId
        varchar DeliveryAddressLine "adresin KOPYASI"
        varchar DeliveryAddressTitle
        varchar DeliveryCity
        varchar DeliveryDistrict
        decimal DeliveryFee
        decimal DeliveryLatitude
        decimal DeliveryLongitude
        varchar DeliveryPhone
        datetime ExpiresAt
        bigint MarketId FK
        varchar OrderNumber UK "MG-yyyyMMdd-000001"
        enum OrderType "Pickup|HomeDelivery"
        datetime OutForDeliveryAt
        datetime PaidAt
        bigint PaidByUserId
        bigint PaidPaymentId
        enum PaymentOption "Online|CashOnDelivery|CardOnDelivery"
        enum PaymentStatus "Unpaid|Paid|Refunding|Refunded"
        datetime ReadyAt
        datetime RefundedAt
        varchar RejectionReason
        enum Status "AwaitingPayment..Delivered"
        decimal SubTotal
        decimal TotalAmount
        datetime UpdatedAt
    }
    OrderItems {
        bigint Id PK
        decimal LineTotal
        bigint MarketId FK
        bigint MarketProductId FK
        bigint OrderId FK
        varchar ProductNameSnapshot
        decimal Quantity
        varchar Unit
        decimal UnitPrice
        decimal UnitPurchasePrice
    }
    OrderStatusHistory {
        bigint Id PK
        varchar ChangedByType
        bigint ChangedByUserId
        datetime CreatedAt
        varchar FromStatus
        varchar Note
        bigint OrderId FK
        varchar ToStatus
    }
    OrderPayments {
        bigint Id PK
        decimal Amount
        varchar CardAssociation
        varchar CardLast4
        varchar ClientIp
        datetime CompletedAt
        varchar ConversationId UK
        datetime CreatedAt
        varchar Currency
        varchar ErrorMessage
        bool IsTest "sandbox ödemesi"
        bigint MarketId FK
        varchar Method
        bigint OrderId FK
        varchar PaymentPageUrl
        enum Provider "Iyzico|Manual"
        varchar ProviderPaymentId
        varchar ProviderToken UK
        varchar ProviderTransactionId
        bigint RecordedByUserId
        enum Status "Initiated|Succeeded|Failed|Expired|Refunded"
        datetime UpdatedAt
    }
    PaymentRefunds {
        bigint Id PK
        decimal Amount
        int Attempts
        datetime CompletedAt
        datetime CreatedAt
        varchar LastError
        datetime NextAttemptAt
        bigint OrderId FK
        bigint PaymentId FK, UK "UNIQUE"
        varchar ProviderReference
        varchar Reason
        varchar ResolutionNote
        bigint ResolvedByUserId
        enum Status "Pending|Processing|Succeeded|Failed"
        datetime UpdatedAt
    }
    Sales {
        bigint Id PK
        datetime CreatedAt
        bigint CreatedByUserId FK
        datetime DeletedAt "fatura iptali"
        bool IsTestPayment
        bigint MarketId FK
        bigint OrderId FK, UK
        varchar PaymentMethod
        datetime SaleDate
        enum Source "Pos|Online"
        decimal TotalAmount
        datetime UpdatedAt
    }
    SaleItems {
        bigint Id PK
        decimal LineTotal
        bigint MarketId FK
        bigint MarketProductId FK
        varchar ProductNameSnapshot
        decimal Quantity
        bigint SaleId FK
        varchar Unit
        decimal UnitPrice
        decimal UnitPurchasePrice
    }
    CariAccounts {
        bigint Id PK
        varchar Address
        datetime CreatedAt
        varchar Email
        bool IsDeleted
        bigint MarketId FK
        varchar Name
        varchar Note
        varchar Phone
        varchar TaxNumber
        varchar TaxOffice
        enum Type "Supplier|Customer|Both"
        datetime UpdatedAt
    }
    CariMovements {
        bigint Id PK
        bigint CariAccountId FK
        datetime CreatedAt
        bigint CreatedByUserId
        decimal Credit
        decimal Debit
        varchar Description
        bigint MarketId FK
        datetime MovementDate
        varchar PaymentMethod
        bigint PurchaseId FK
        varchar Type
    }
    Purchases {
        bigint Id PK
        bigint CariAccountId FK
        datetime CreatedAt
        bigint CreatedByUserId FK
        datetime DeletedAt
        varchar DocumentNo
        datetime InvoiceDate
        bigint MarketId FK
        varchar Note
        varchar PaymentMethod
        decimal TotalAmount
        datetime UpdatedAt
    }
    PurchaseItems {
        bigint Id PK
        decimal LineTotal
        bigint MarketId FK
        bigint MarketProductId FK
        varchar ProductNameSnapshot
        bigint PurchaseId FK
        decimal Quantity
        varchar Unit
        decimal UnitPrice
    }
    Addresses {
        bigint Id PK
        varchar ApartmentNo
        varchar BuildingNo
        varchar City
        datetime CreatedAt
        varchar Directions
        varchar District
        varchar Floor
        bool IsDefault
        decimal Latitude
        decimal Longitude
        varchar Neighborhood
        varchar Street
        varchar Title
        datetime UpdatedAt
        bigint UserId FK
    }
    Favorites {
        bigint Id PK
        datetime CreatedAt
        bigint MarketId FK
        bigint UserId FK
    }
    Reviews {
        bigint Id PK
        varchar Comment "en fazla 500"
        datetime CreatedAt
        bigint CustomerUserId FK
        datetime DeletedAt
        datetime HiddenAt
        bigint HiddenByUserId
        varchar HiddenReason
        bool IsVisible
        bigint MarketId FK
        bigint OrderId FK, UK "UNIQUE"
        int Rating "CHECK 1-5"
        datetime UpdatedAt
    }
    ReviewAudits {
        bigint Id PK
        varchar Action
        varchar ActorType
        bigint ActorUserId
        datetime CreatedAt
        varchar NewComment
        int NewRating
        varchar Note
        varchar OldComment
        int OldRating
        bigint ReviewId FK
    }
    Notifications {
        bigint Id PK
        datetime CreatedAt
        int EmailAttempts
        varchar EmailStatus
        bool IsRead
        varchar Message
        bigint OrderId
        varchar Title
        bigint UserId FK
    }
```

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
