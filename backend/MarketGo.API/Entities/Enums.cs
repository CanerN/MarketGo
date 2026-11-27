namespace MarketGo.API.Entities;

public enum MarketStatus { Pending, Approved, Rejected, Suspended }
public enum UnitType { Piece, Kilogram }
/// <summary>AwaitingPayment: online ödemesi henüz tamamlanmamış sipariş (markete iletilmez).</summary>
public enum OrderStatus { Pending, Approved, Preparing, Ready, OutForDelivery, Delivered, Rejected, Cancelled, AwaitingPayment }
public enum OrderType { Pickup, HomeDelivery }
/// <summary>
/// Online: uygulama üzerinden (ödeme kuruluşu). CashOnDelivery / CardOnDelivery: kapıda nakit / POS (yalnızca eve teslimat).
/// PayAtStore yalnızca eski kayıtlar içindir; yeni siparişte kabul edilmez.
/// </summary>
public enum PaymentOption { PayAtStore, CashOnDelivery, Online, CardOnDelivery }
public enum PaymentMethod { Cash, Card, Transfer, Online }
public enum PurchasePaymentMethod { OpenAccount, Cash, Card, Transfer }
public enum CariType { Supplier, Customer, Both }
/// <summary>Collection=Tahsilat (alacak), Payment=Ödeme (borç), Debit=Borçlandırma, Credit=Alacaklandırma, PurchaseInvoice=Alış faturası (alacak).</summary>
public enum CariMovementType { Collection, Payment, Debit, Credit, PurchaseInvoice }
public enum PaymentStatus { Unpaid, Paid, Refunding, Refunded }
public enum PaymentProvider { Iyzico, Manual }
public enum PaymentAttemptStatus { Initiated, Succeeded, Failed, Expired, Refunded }
public enum RefundStatus { Pending, Processing, Succeeded, Failed }
public enum EmailDeliveryStatus { Pending, Sent, Skipped, Failed }
public enum ReservationStatus { Active, Released, Committed }
public enum ReleaseReason { Rejected, CancelledByCustomer, CancelledByMarket, Expired }
public enum MovementType { ManualIn, ManualOut, Adjustment, PosSale, OrderDelivery, Purchase, InvoiceEdit, InvoiceCancel }
public enum SaleSource { Pos, Online }
public enum ActorType { Customer, Market, System, Admin }

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string MarketOwner = "MarketOwner";
    public const string Customer = "Customer";
    public const string Employee = "Employee";
    public static readonly string[] All = [Admin, MarketOwner, Customer, Employee];
}
