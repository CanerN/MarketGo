using System.ComponentModel.DataAnnotations;
using MarketGo.API.Entities;

namespace MarketGo.API.DTOs;

// ---------- Auth ----------
public class RegisterCustomerRequest
{
    [Required, StringLength(150, MinimumLength = 2)] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 8)] public string Password { get; set; } = "";
    [Required(ErrorMessage = "Şifre tekrarı gereklidir."), Compare(nameof(Password), ErrorMessage = "Şifreler eşleşmiyor.")]
    public string ConfirmPassword { get; set; } = "";
    [Required(ErrorMessage = "E-posta doğrulama kodu gereklidir."), StringLength(6, MinimumLength = 6)]
    public string EmailCode { get; set; } = "";
    [StringLength(20)] public string? Phone { get; set; }
}

public class SendEmailCodeRequest
{
    [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
}

public class VerifyEmailCodeRequest
{
    [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
    [Required, StringLength(6, MinimumLength = 6)] public string Code { get; set; } = "";
}

public class RegisterOwnerRequest : RegisterCustomerRequest
{
    [Required, StringLength(150, MinimumLength = 2)] public string MarketName { get; set; } = "";
    [Required, StringLength(20)] public string MarketPhone { get; set; } = "";
    [Required, StringLength(80)] public string City { get; set; } = "";
    [Required, StringLength(80)] public string District { get; set; } = "";
    [Required, StringLength(300)] public string AddressLine { get; set; } = "";
    [Range(-90, 90)] public decimal Latitude { get; set; }
    [Range(-180, 180)] public decimal Longitude { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
}

public class LoginRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}

public record ProfileDto(string FullName, string Email, string? Phone, DateTime CreatedAt);

public class UpdateProfileRequest
{
    [Required(ErrorMessage = "Ad soyad gereklidir."), StringLength(150, MinimumLength = 2, ErrorMessage = "Ad soyad 2-150 karakter olmalıdır.")]
    public string FullName { get; set; } = "";
    [StringLength(20)] public string? Phone { get; set; }
}

public class ChangePasswordRequest
{
    [Required(ErrorMessage = "Mevcut şifre gereklidir.")] public string CurrentPassword { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 8, ErrorMessage = "Yeni şifre en az 8 karakter olmalıdır.")] public string NewPassword { get; set; } = "";
    [Required(ErrorMessage = "Şifre tekrarı gereklidir."), Compare(nameof(NewPassword), ErrorMessage = "Şifreler eşleşmiyor.")]
    public string ConfirmPassword { get; set; } = "";
}

public class ChangeEmailCodeRequest
{
    [Required, EmailAddress(ErrorMessage = "Geçerli bir e-posta girin."), StringLength(200)] public string NewEmail { get; set; } = "";
    [Required(ErrorMessage = "Mevcut şifre gereklidir.")] public string CurrentPassword { get; set; } = "";
}

public class ConfirmEmailChangeRequest
{
    [Required, EmailAddress, StringLength(200)] public string NewEmail { get; set; } = "";
    [Required(ErrorMessage = "Doğrulama kodu gereklidir."), StringLength(6, MinimumLength = 6)] public string Code { get; set; } = "";
}

public record UserDto(long Id, string FullName, string Email, string[] Roles, string? MarketStatus);
public record AuthResponse(string AccessToken, int ExpiresInSeconds, UserDto User);

// ---------- Market ürünleri (her market kendi kataloğu) ----------
public class UpdateMarketProductRequest
{
    [StringLength(20)] public string? Barcode { get; set; }
    [Required(ErrorMessage = "Ürün adı gereklidir."), StringLength(200, MinimumLength = 2, ErrorMessage = "Ürün adı 2-200 karakter olmalıdır.")]
    public string Name { get; set; } = "";
    [StringLength(100)] public string? BrandName { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    [Range(1, long.MaxValue, ErrorMessage = "Kategori seçilmelidir.")] public long CategoryId { get; set; }
    public UnitType Unit { get; set; }
    [Range(0.01, 1000000, ErrorMessage = "Satış fiyatı 0'dan büyük olmalıdır.")] public decimal SalePrice { get; set; }
    [Range(0, 1000000, ErrorMessage = "Alış fiyatı negatif olamaz.")] public decimal? PurchasePrice { get; set; }
    [Range(0, 1000000, ErrorMessage = "Kritik stok seviyesi negatif olamaz.")] public decimal CriticalStockLevel { get; set; }
    public bool IsAvailableForOnlineOrder { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

public class CreateMarketProductRequest : UpdateMarketProductRequest
{
    /// <summary>Ürünle birlikte açılacak başlangıç stoğu (0 olabilir).</summary>
    [Range(0, 100000, ErrorMessage = "Başlangıç stoğu 0-100000 arasında olmalıdır.")] public decimal InitialStock { get; set; }
}

public class CategoryRequest
{
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = "";
    public int SortOrder { get; set; }
}

// ---------- Stok ----------
public class StockChangeRequest
{
    [Range(0.001, 100000)] public decimal Quantity { get; set; }
    [StringLength(250)] public string? Reason { get; set; }
}

public class StockAdjustRequest
{
    [Range(0, 100000)] public decimal TargetQuantity { get; set; }
    [Required, StringLength(250, MinimumLength = 3)] public string Reason { get; set; } = "";
}

// ---------- Satış / Sipariş ----------
public class LineItemRequest
{
    [Range(1, long.MaxValue)] public long MarketProductId { get; set; }
    [Range(0.001, 100000)] public decimal Quantity { get; set; }
}

public class CreateSaleRequest
{
    [Required, MinLength(1), MaxLength(100)] public List<LineItemRequest> Items { get; set; } = new();
    public PaymentMethod PaymentMethod { get; set; }
}

public class CreateOrderRequest
{
    [Range(1, long.MaxValue)] public long MarketId { get; set; }
    [Required, MinLength(1), MaxLength(100)] public List<LineItemRequest> Items { get; set; } = new();
    /// <summary>Pickup (Gel-Al) veya HomeDelivery (Eve teslimat).</summary>
    public OrderType OrderType { get; set; } = OrderType.Pickup;
    /// <summary>Gel-Al: yalnızca Online. Eve teslimat: Online, CashOnDelivery veya CardOnDelivery.</summary>
    public PaymentOption PaymentOption { get; set; }
    [StringLength(500)] public string? CustomerNote { get; set; }
    [StringLength(36)] public string? ClientRequestId { get; set; }

    /// <summary>Eve teslimatta zorunlu: müşterinin KENDİ kayıtlı adreslerinden biri (sunucuda sahiplik kontrol edilir).</summary>
    public long? DeliveryAddressId { get; set; }
}

public class OrderActionRequest
{
    [StringLength(500)] public string? Reason { get; set; }
    /// <summary>Kapıda ödemeli teslimde: ödemenin alındığı onayı.</summary>
    public bool PaymentReceived { get; set; }
    /// <summary>Kapıda ödemeli teslimde: Cash veya Card.</summary>
    public PaymentMethod? PaymentMethod { get; set; }
    /// <summary>"Yola çıktı" adımında isteğe bağlı kurye adı.</summary>
    [StringLength(100)] public string? CourierName { get; set; }
}

public class MarketSettingsRequest
{
    public bool HomeDeliveryEnabled { get; set; }
    [Range(0, 10000, ErrorMessage = "Teslimat ücreti 0-10.000 ₺ arasında olmalıdır.")] public decimal DeliveryFee { get; set; }
    [Range(0, 100000, ErrorMessage = "Minimum sepet tutarı 0-100.000 ₺ arasında olmalıdır.")] public decimal MinDeliveryOrderAmount { get; set; }
    [Range(5, 240, ErrorMessage = "Onay süresi 5-240 dakika arasında olmalıdır.")] public int PendingOrderTimeoutMinutes { get; set; } = 30;
    [Range(0, 100, ErrorMessage = "Teslimat yarıçapı 0-100 km arasında olmalıdır (0 = sınır yok).")] public decimal DeliveryRadiusKm { get; set; } = 5;
}

public class ResolveRefundRequest
{
    [Required(ErrorMessage = "Açıklama gereklidir."), StringLength(500, MinimumLength = 3)] public string Note { get; set; } = "";
}

public class RejectMarketRequest
{
    [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; } = "";
}

// ---------- Çıktılar ----------
public record OrderItemDto(long MarketProductId, string Name, string Unit, decimal Quantity, decimal UnitPrice, decimal LineTotal);
public class OrderDto
{
    public long Id { get; init; }
    public string OrderNumber { get; init; } = "";
    public long MarketId { get; init; }
    public string MarketName { get; init; } = "";
    public string? MarketPhone { get; init; }
    public string? MarketAddress { get; init; }
    public string Status { get; init; } = "";
    public string OrderType { get; init; } = "";
    public string PaymentOption { get; init; } = "";
    public string PaymentStatus { get; init; } = "";
    public decimal SubTotal { get; init; }
    public decimal DeliveryFee { get; init; }
    public decimal TotalAmount { get; init; }
    public string CustomerName { get; init; } = "";
    public string? CustomerPhone { get; init; }
    public string? CustomerNote { get; init; }
    public string? RejectionReason { get; init; }
    public string? CancellationReason { get; init; }
    public string? CancelledBy { get; init; }
    public string? DeliveryAddressTitle { get; init; }
    public string? DeliveryAddressLine { get; init; }
    public string? DeliveryDistrict { get; init; }
    public string? DeliveryCity { get; init; }
    public string? DeliveryPhone { get; init; }
    public string? CourierName { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ExpiresAt { get; init; }
    public DateTime? PaidAt { get; init; }
    public DateTime? ReadyAt { get; init; }
    public DateTime? OutForDeliveryAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
    /// <summary>Siparişi ödeyen kayıt: Online, Cash veya Card.</summary>
    public string? PaidWith { get; init; }
    /// <summary>Ödeme kuruluşunun test ortamında alındı (gerçek tahsilat değil).</summary>
    public bool IsTestPayment { get; init; }
    public string? CardLast4 { get; init; }
    /// <summary>Son ödeme denemesi başarısızsa nedeni (müşteri tekrar deneyebilir).</summary>
    public string? LastPaymentError { get; init; }
    public string? RefundStatus { get; init; }
    public decimal? RefundAmount { get; init; }
    public DateTime? RefundedAt { get; init; }
    public List<OrderItemDto> Items { get; init; } = new();
    /// <summary>Müşterinin bu siparişe yaptığı değerlendirme (yalnızca müşteri uçlarında doldurulur).</summary>
    public MarketGo.API.Services.ReviewDto? MyReview { get; set; }
}

public record StartPaymentResponse(string PaymentPageUrl, bool IsTest);
public record PaymentConfigDto(bool OnlinePaymentAvailable, bool TestMode, string Provider);
public record RefundAdminDto(long Id, long OrderId, string OrderNumber, string MarketName, string CustomerName, decimal Amount,
    string Status, string Reason, int Attempts, string? LastError, bool IsTest, string? ProviderPaymentId, string? ResolutionNote,
    DateTime CreatedAt, DateTime? CompletedAt);

// ---------- Cari hesaplar ----------
public class CariRequest
{
    [Required(ErrorMessage = "Cari adı gereklidir."), StringLength(150, MinimumLength = 2, ErrorMessage = "Cari adı 2-150 karakter olmalıdır.")]
    public string Name { get; set; } = "";
    public CariType Type { get; set; } = CariType.Supplier;
    [StringLength(20)] public string? Phone { get; set; }
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin."), StringLength(200)] public string? Email { get; set; }
    [RegularExpression(@"^\d{10,11}$", ErrorMessage = "Vergi/TC kimlik no 10 veya 11 haneli olmalıdır.")] public string? TaxNumber { get; set; }
    [StringLength(100)] public string? TaxOffice { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

public class CariMovementRequest
{
    /// <summary>Collection (tahsilat), Payment (ödeme), Debit (borçlandır), Credit (alacaklandır). PurchaseInvoice elle girilemez.</summary>
    public CariMovementType Type { get; set; }
    [Range(0.01, 100000000, ErrorMessage = "Tutar 0'dan büyük olmalıdır.")] public decimal Amount { get; set; }
    /// <summary>Tahsilat/ödemede zorunlu: Cash, Card, Transfer.</summary>
    public PaymentMethod? PaymentMethod { get; set; }
    public DateTime? Date { get; set; }
    [StringLength(300)] public string? Description { get; set; }
}

// ---------- Fatura satırları (alış + satış düzenleme) ----------
public class InvoiceLineRequest
{
    [Range(1, long.MaxValue)] public long MarketProductId { get; set; }
    [Range(0.001, 100000, ErrorMessage = "Miktar 0'dan büyük olmalıdır.")] public decimal Quantity { get; set; }
    [Range(0, 1000000, ErrorMessage = "Birim fiyat negatif olamaz.")] public decimal UnitPrice { get; set; }
}

public class PurchaseRequest
{
    [Range(1, long.MaxValue, ErrorMessage = "Cari seçilmelidir.")] public long CariAccountId { get; set; }
    [StringLength(50)] public string? DocumentNo { get; set; }
    public DateTime? InvoiceDate { get; set; }
    public PurchasePaymentMethod PaymentMethod { get; set; }
    [StringLength(500)] public string? Note { get; set; }
    [Required, MinLength(1, ErrorMessage = "En az bir ürün girilmelidir."), MaxLength(200)] public List<InvoiceLineRequest> Items { get; set; } = new();
}

public class UpdateSaleRequest
{
    public DateTime? SaleDate { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    [Required, MinLength(1, ErrorMessage = "En az bir ürün olmalıdır."), MaxLength(200)] public List<InvoiceLineRequest> Items { get; set; } = new();
}
