using Microsoft.AspNetCore.Identity;

namespace MarketGo.API.Entities;

public class User : IdentityUser<long>
{
    public string FullName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Role : IdentityRole<long>
{
    public Role() { }
    public Role(string name) : base(name) { }
}

public class RefreshToken
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
    public long? ReplacedByTokenId { get; set; }
    public string? CreatedByIp { get; set; }
}

public class Market
{
    public long Id { get; set; }
    public long OwnerUserId { get; set; }
    public User? Owner { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Phone { get; set; } = "";
    public string City { get; set; } = "";
    public string District { get; set; } = "";
    public string AddressLine { get; set; } = "";
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public string? ImageUrl { get; set; }
    public MarketStatus Status { get; set; } = MarketStatus.Pending;
    public string? RejectionReason { get; set; }
    public long? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public bool IsAcceptingOrders { get; set; } = true;
    public bool PickupEnabled { get; set; } = true;
    /// <summary>Yalnızca kendi kuryesi olan market açar.</summary>
    public bool HomeDeliveryEnabled { get; set; } = false;
    public decimal DeliveryFee { get; set; }
    public decimal MinDeliveryOrderAmount { get; set; }
    /// <summary>Market konumuna göre teslimat yarıçapı (km). 0 = mesafe sınırı yok (yalnızca il kontrolü).</summary>
    public decimal DeliveryRadiusKm { get; set; } = 5;
    /// <summary>Geçici kapanış ("bugün kapalıyız"). Doluysa market kapalı sayılır; TemporarilyClosedUntil geçince kendiliğinden açılır.</summary>
    public bool IsTemporarilyClosed { get; set; }
    /// <summary>Geçici kapanışın bitişi (UTC). null = elle açılana kadar.</summary>
    public DateTime? TemporarilyClosedUntil { get; set; }
    /// <summary>Pending siparişin otomatik iptal süresi (dakika).</summary>
    public int PendingOrderTimeoutMinutes { get; set; } = 30;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Category
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Markete ait ürün. Her market kendi kataloğunu bağımsız yönetir (ortak katalog yok).
/// Aynı barkod farklı marketlerde olabilir; aynı market içinde tekildir. Barkodsuz ürün serbesttir.
/// Ürünler silinmez, pasife alınır: sipariş/satış kalemleri ad ve fiyatın kopyasını tutar.
/// </summary>
public class MarketProduct
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public string? Barcode { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public string? BrandName { get; set; }
    public string? Description { get; set; }
    public long CategoryId { get; set; }
    public Category? Category { get; set; }
    public UnitType Unit { get; set; }
    public string? ImageUrl { get; set; }
    public decimal SalePrice { get; set; }
    public decimal? PurchasePrice { get; set; }
    public decimal CriticalStockLevel { get; set; }
    public bool IsAvailableForOnlineOrder { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<StockBatch> Batches { get; set; } = new();
}

public class StockBatch
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public long MarketProductId { get; set; }
    public MarketProduct? MarketProduct { get; set; }
    public string BatchCode { get; set; } = "DEFAULT";
    public DateOnly? ExpiryDate { get; set; }
    public decimal OnHandQuantity { get; set; }
    public decimal ReservedQuantity { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class StockMovement
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public long MarketProductId { get; set; }
    public long StockBatchId { get; set; }
    public MovementType MovementType { get; set; }
    public decimal QuantityChange { get; set; }
    public decimal OnHandAfter { get; set; }
    public string? Reason { get; set; }
    public long? SaleId { get; set; }
    public long? PurchaseId { get; set; }
    public long? OrderId { get; set; }
    public long? StockReservationId { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class StockReservation
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public long MarketProductId { get; set; }
    public long OrderItemId { get; set; }
    public OrderItem? OrderItem { get; set; }
    public long StockBatchId { get; set; }
    public decimal Quantity { get; set; }
    public ReservationStatus Status { get; set; } = ReservationStatus.Active;
    public ReleaseReason? ReleaseReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
}

public class Order
{
    public long Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public long MarketId { get; set; }
    public Market? Market { get; set; }
    public long CustomerUserId { get; set; }
    public string? ClientRequestId { get; set; }
    public OrderType OrderType { get; set; } = OrderType.Pickup;
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public PaymentOption PaymentOption { get; set; }
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;
    public decimal SubTotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal TotalAmount { get; set; }
    public string CustomerNameSnapshot { get; set; } = "";
    public string? CustomerPhoneSnapshot { get; set; }
    public string? CustomerNote { get; set; }
    public string? RejectionReason { get; set; }
    public string? CancellationReason { get; set; }
    public ActorType? CancelledBy { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public long? PaidByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? ReadyAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? OutForDeliveryAt { get; set; }
    public DateTime? RefundedAt { get; set; }
    /// <summary>Siparişi ödenmiş sayan ödeme kaydı (online ya da kapıda alınan).</summary>
    public long? PaidPaymentId { get; set; }
    // Eve teslimat — seçilen kayıtlı adresin sipariş anındaki KOPYASI (adres sonradan değişse/silinse de sipariş etkilenmez)
    /// <summary>Kaynak adresin Id'si (yalnızca bilgi; FK yok, adres silinebilir).</summary>
    public long? DeliveryAddressId { get; set; }
    public string? DeliveryAddressTitle { get; set; }
    public decimal? DeliveryLatitude { get; set; }
    public decimal? DeliveryLongitude { get; set; }
    public string? DeliveryAddressLine { get; set; }
    public string? DeliveryDistrict { get; set; }
    public string? DeliveryCity { get; set; }
    public string? DeliveryPhone { get; set; }
    public string? CourierName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<OrderItem> Items { get; set; } = new();
    public List<OrderPayment> Payments { get; set; } = new();
}

/// <summary>
/// Bir ödeme denemesi. Online ödemede her "Öde" isteği yeni bir deneme açabilir; kapıda ödemede teslimde tek kayıt oluşur.
/// Kart bilgisi asla tutulmaz (ödeme kuruluşunun sayfasında girilir).
/// </summary>
public class OrderPayment
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long MarketId { get; set; }
    public PaymentProvider Provider { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentAttemptStatus Status { get; set; } = PaymentAttemptStatus.Initiated;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "TRY";
    /// <summary>Ödeme kuruluşunun test (sandbox) ortamında alındı: gerçek tahsilat DEĞİLDİR.</summary>
    public bool IsTest { get; set; }
    public string ConversationId { get; set; } = "";
    public string? ProviderToken { get; set; }
    public string? PaymentPageUrl { get; set; }
    public string? ProviderPaymentId { get; set; }
    public string? ProviderTransactionId { get; set; }
    public string? CardLast4 { get; set; }
    public string? CardAssociation { get; set; }
    public string? ClientIp { get; set; }
    public string? ErrorMessage { get; set; }
    public long? RecordedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public PaymentRefund? Refund { get; set; }
}

/// <summary>
/// İade talebi (outbox). Sipariş reddi/iptali ile AYNI transaction'da oluşur; ödeme kuruluşuna çağrı commit'ten sonra yapılır.
/// Ödeme başına en fazla bir (tam) iade. Sonucu belirsiz kalan iade otomatik tekrarlanmaz, yönetici kontrolüne düşer.
/// </summary>
public class PaymentRefund
{
    public long Id { get; set; }
    public long PaymentId { get; set; }
    public OrderPayment? Payment { get; set; }
    public long OrderId { get; set; }
    public decimal Amount { get; set; }
    public RefundStatus Status { get; set; } = RefundStatus.Pending;
    public string Reason { get; set; } = "";
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public string? ProviderReference { get; set; }
    public string? LastError { get; set; }
    public long? ResolvedByUserId { get; set; }
    public string? ResolutionNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}

/// <summary>
/// Haftalık çalışma saati (gün başına tek aralık). Saatler marketin YEREL saatidir (Türkiye).
/// CloseTime &lt;= OpenTime ise aralık ertesi güne taşar (ör. 18:00–02:00; 08:00–00:00).
/// </summary>
public class MarketWorkingHour
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    /// <summary>0 = Pazar … 6 = Cumartesi (System.DayOfWeek).</summary>
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly? OpenTime { get; set; }
    public TimeOnly? CloseTime { get; set; }
    public bool IsClosed { get; set; }
}

/// <summary>Müşterinin favori marketi. (UserId, MarketId) benzersiz.</summary>
public class Favorite
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long MarketId { get; set; }
    public Market? Market { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Teslim edilmiş siparişin değerlendirmesi. Sipariş başına tek kayıt (OrderId UNIQUE).
/// (OrderId, MarketId, CustomerUserId) bileşik FK ile siparişe bağlıdır: yorumun marketi ve sahibi veritabanı seviyesinde de siparişle aynıdır.
/// Silme/gizleme fiziksel değildir; her değişiklik ReviewAudits'e yazılır.
/// </summary>
public class Review
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long MarketId { get; set; }
    public long CustomerUserId { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; }
    /// <summary>Yönetici moderasyonu. false ise herkese açık listelerde ve ortalamada yer almaz.</summary>
    public bool IsVisible { get; set; } = true;
    public string? HiddenReason { get; set; }
    public long? HiddenByUserId { get; set; }
    public DateTime? HiddenAt { get; set; }
    /// <summary>Müşteri sildiyse dolu (kayıt denetim için korunur).</summary>
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public enum ReviewAuditAction { Created, Edited, Deleted, Restored, Hidden, Shown }

/// <summary>Yorum denetim geçmişi: kim, ne zaman, önceki puan/metin.</summary>
public class ReviewAudit
{
    public long Id { get; set; }
    public long ReviewId { get; set; }
    public ReviewAuditAction Action { get; set; }
    public long? ActorUserId { get; set; }
    public ActorType ActorType { get; set; }
    public int? OldRating { get; set; }
    public string? OldComment { get; set; }
    public int? NewRating { get; set; }
    public string? NewComment { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Müşterinin kayıtlı teslimat adresi. Kullanıcı başına en fazla 5 (sunucuda, kullanıcı satırı kilitlenerek kontrol edilir).</summary>
public class CustomerAddress
{
    public long Id { get; set; }
    public long UserId { get; set; }
    /// <summary>Ev, İş, Okul, Yazlık, Diğer ya da kullanıcının verdiği ad.</summary>
    public string Title { get; set; } = "";
    public string City { get; set; } = "";
    public string District { get; set; } = "";
    public string Neighborhood { get; set; } = "";
    public string Street { get; set; } = "";
    public string BuildingNo { get; set; } = "";
    public string ApartmentNo { get; set; } = "";
    public string? Floor { get; set; }
    public string? Directions { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Uygulama içi bildirim; e-posta kopyası arka planda gönderilir (EmailStatus).</summary>
public class Notification
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long? OrderId { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public bool IsRead { get; set; }
    public EmailDeliveryStatus EmailStatus { get; set; } = EmailDeliveryStatus.Pending;
    public int EmailAttempts { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class OrderItem
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public long MarketId { get; set; }
    public long MarketProductId { get; set; }
    public string ProductNameSnapshot { get; set; } = "";
    public UnitType Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    /// <summary>Sipariş anındaki alış fiyatı kopyası (yaklaşık brüt kâr için).</summary>
    public decimal? UnitPurchasePrice { get; set; }
    public decimal LineTotal { get; set; }
}

public class OrderStatusHistory
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public OrderStatus? FromStatus { get; set; }
    public OrderStatus ToStatus { get; set; }
    public long? ChangedByUserId { get; set; }
    public ActorType ChangedByType { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Sale
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public SaleSource Source { get; set; }
    public long? OrderId { get; set; }
    public long CreatedByUserId { get; set; }
    public DateTime SaleDate { get; set; } = DateTime.UtcNow;
    public decimal TotalAmount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    /// <summary>Online ödeme test ortamında alındı: ciro raporlarına gerçek tahsilat olarak girmez.</summary>
    public bool IsTestPayment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    /// <summary>Fatura silindiyse (iptal) dolu. Kayıt fiziksel olarak silinmez; raporlar bu satışları saymaz.</summary>
    public DateTime? DeletedAt { get; set; }
    public List<SaleItem> Items { get; set; } = new();
}

public class SaleItem
{
    public long Id { get; set; }
    public long SaleId { get; set; }
    public long MarketId { get; set; }
    public long MarketProductId { get; set; }
    public string ProductNameSnapshot { get; set; } = "";
    public UnitType Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal? UnitPurchasePrice { get; set; }
    public decimal LineTotal { get; set; }
}

// ---------- Cari hesaplar ----------
/// <summary>Marketin tedarikçi/müşteri cari kartı. Bakiye = Σ Borç − Σ Alacak (hareketlerden hesaplanır).</summary>
public class CariAccount
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public string Name { get; set; } = "";
    public CariType Type { get; set; } = CariType.Supplier;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? TaxNumber { get; set; }
    public string? TaxOffice { get; set; }
    public string? Address { get; set; }
    public string? Note { get; set; }
    /// <summary>Silinen cari gizlenir; geçmiş fatura ve hareketler korunur.</summary>
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class CariMovement
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public long CariAccountId { get; set; }
    public CariMovementType Type { get; set; }
    /// <summary>Cari borçlanır (bakiyeyi artırır).</summary>
    public decimal Debit { get; set; }
    /// <summary>Cari alacaklanır (bakiyeyi azaltır).</summary>
    public decimal Credit { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }
    public string? Description { get; set; }
    public DateTime MovementDate { get; set; } = DateTime.UtcNow;
    /// <summary>Alış faturasından otomatik oluştuysa dolu; bu hareketler elle silinemez.</summary>
    public long? PurchaseId { get; set; }
    public long? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---------- Alış faturası ----------
public class Purchase
{
    public long Id { get; set; }
    public long MarketId { get; set; }
    public long CariAccountId { get; set; }
    public CariAccount? CariAccount { get; set; }
    /// <summary>Tedarikçinin fatura/irsaliye numarası (isteğe bağlı).</summary>
    public string? DocumentNo { get; set; }
    public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;
    public PurchasePaymentMethod PaymentMethod { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Note { get; set; }
    public long CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public List<PurchaseItem> Items { get; set; } = new();
}

public class PurchaseItem
{
    public long Id { get; set; }
    public long PurchaseId { get; set; }
    public long MarketId { get; set; }
    public long MarketProductId { get; set; }
    public string ProductNameSnapshot { get; set; } = "";
    public UnitType Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}
