using System.Net;
using System.Net.Mail;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketGo.API.Services;

public record NotificationDto(long Id, long? OrderId, string Title, string Message, bool IsRead, DateTime CreatedAt);
public record NotificationListDto(int UnreadCount, List<NotificationDto> Items);

/// <summary>
/// Bildirimler sipariş değişikliğiyle AYNI transaction'da yazılır (sipariş geri alınırsa bildirim de oluşmaz).
/// E-posta kopyası commit'ten sonra arka plan servisinde gönderilir; SMTP hatası sipariş akışını etkilemez.
/// </summary>
public class NotificationService(AppDbContext db, IOptions<SmtpOptions> smtp, ILogger<NotificationService> log)
{
    private const int MaxEmailAttempts = 3;

    /// <summary>Change tracker'a ekler; çağıran SaveChanges yapar.</summary>
    public void Add(long userId, long? orderId, string title, string message)
        => db.Notifications.Add(new Notification { UserId = userId, OrderId = orderId, Title = title, Message = message });

    public async Task<NotificationListDto> ListAsync(long userId)
    {
        var items = await db.Notifications.AsNoTracking().Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(30)
            .Select(n => new NotificationDto(n.Id, n.OrderId, n.Title, n.Message, n.IsRead, DateTime.SpecifyKind(n.CreatedAt, DateTimeKind.Utc)))
            .ToListAsync();
        var unread = await db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
        return new NotificationListDto(unread, items);
    }

    public Task MarkAllReadAsync(long userId) =>
        db.Notifications.Where(n => n.UserId == userId && !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

    /// <summary>Bekleyen bildirimlerin e-postalarını gönderir. SMTP tanımlı değilse "Skipped" olarak işaretler.</summary>
    public async Task<int> SendPendingEmailsAsync(int batchSize = 20)
    {
        var o = smtp.Value;
        var pending = await db.Notifications
            .Where(n => n.EmailStatus == EmailDeliveryStatus.Pending)
            .OrderBy(n => n.Id).Take(batchSize)
            .Join(db.Users, n => n.UserId, u => u.Id, (n, u) => new { n, u.Email })
            .ToListAsync();
        if (pending.Count == 0) return 0;

        var sent = 0;
        foreach (var x in pending)
        {
            if (string.IsNullOrWhiteSpace(o.Host) || string.IsNullOrWhiteSpace(x.Email))
            {
                x.n.EmailStatus = EmailDeliveryStatus.Skipped;
                continue;
            }
            try
            {
                using var msg = new MailMessage
                {
                    From = new MailAddress(o.From, o.FromName),
                    Subject = $"MarketGo: {x.n.Title}",
                    Body = $"Merhaba,\n\n{x.n.Message}\n\nSiparişlerinizi MarketGo uygulamasından takip edebilirsiniz."
                };
                msg.To.Add(x.Email);
                using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl };
                if (!string.IsNullOrEmpty(o.User)) client.Credentials = new NetworkCredential(o.User, o.Password);
                await client.SendMailAsync(msg);
                x.n.EmailStatus = EmailDeliveryStatus.Sent;
                sent++;
            }
            catch (Exception ex)
            {
                x.n.EmailAttempts++;
                if (x.n.EmailAttempts >= MaxEmailAttempts) x.n.EmailStatus = EmailDeliveryStatus.Failed;
                log.LogWarning(ex, "Bildirim e-postası gönderilemedi (#{Id})", x.n.Id);
            }
        }
        await db.SaveChangesAsync();
        return sent;
    }
}

/// <summary>Sipariş olaylarının müşteri / market sahibi için bildirim metinleri.</summary>
public static class OrderMessages
{
    public static string Money(decimal v) => v.ToString("N2", new System.Globalization.CultureInfo("tr-TR")) + " ₺";

    public const string RefundNote = " Online ödemenizin iadesi başlatıldı; tamamlandığında ayrıca bildirim alacaksınız.";

    public static (string Title, string Message)? ForCustomer(Order o, OrderStatus to, string? reason, bool refundStarted)
    {
        var m = o.Market?.Name ?? "Market";
        var refund = refundStarted ? RefundNote : "";
        return to switch
        {
            OrderStatus.Pending when o.PaymentOption == PaymentOption.Online =>
                ("Ödemeniz alındı", $"{o.OrderNumber} numaralı siparişinizin ödemesi alındı ve {m} marketine iletildi."),
            OrderStatus.Approved => ("Siparişiniz onaylandı", $"{m}, {o.OrderNumber} numaralı siparişinizi onayladı ve hazırlayacak."),
            OrderStatus.Ready when o.OrderType == OrderType.Pickup =>
                ("Siparişiniz teslim almaya hazır", $"{o.OrderNumber} numaralı siparişiniz hazır. {m} marketine gelerek teslim alabilirsiniz."),
            OrderStatus.OutForDelivery =>
                ("Siparişiniz yolda", $"{o.OrderNumber} numaralı siparişiniz kuryeye teslim edildi ve adresinize doğru yola çıktı."),
            OrderStatus.Delivered => o.OrderType == OrderType.Pickup
                ? ("Siparişiniz teslim alındı", $"{o.OrderNumber} numaralı siparişiniz teslim alındı. Bizi tercih ettiğiniz için teşekkürler!")
                : ("Siparişiniz teslim edildi", $"{o.OrderNumber} numaralı siparişiniz adresinize teslim edildi. Afiyet olsun!"),
            OrderStatus.Rejected => ("Siparişiniz reddedildi", $"{m}, {o.OrderNumber} numaralı siparişinizi reddetti. Neden: {reason}.{refund}"),
            OrderStatus.Cancelled => ("Siparişiniz iptal edildi", $"{o.OrderNumber} numaralı siparişiniz iptal edildi. Neden: {reason}.{refund}"),
            _ => null
        };
    }

    public static (string Title, string Message) NewOrderForMarket(Order o) =>
        ("Yeni sipariş", $"{o.OrderNumber} · {(o.OrderType == OrderType.Pickup ? "Gel-Al" : "Eve teslimat")} · {Money(o.TotalAmount)} · " +
                         $"{(o.PaymentOption == PaymentOption.Online ? "online ödendi" : o.PaymentOption == PaymentOption.CardOnDelivery ? "kapıda kart" : "kapıda nakit")}. Lütfen onaylayın veya reddedin.");
}
