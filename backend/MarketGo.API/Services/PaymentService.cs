using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketGo.API.Services;

public class AppUrlOptions
{
    /// <summary>Tarayıcının uygulamaya eriştiği adres (ödeme dönüşü ve yönlendirme için). Varsayılan: Cors:Origin.</summary>
    public string PublicUrl { get; set; } = "http://localhost:5173";
}

/// <summary>Ödeme dönüşünün müşteriye gösterilecek sonucu.</summary>
public enum PaymentReturn { Success, Failed, Pending, Refunded }

/// <summary>
/// Online ödeme akışı (iyzico Ödeme Formu):
///  1) StartAsync: sipariş (AwaitingPayment) için ödeme denemesi açar, müşteri ödeme kuruluşunun sayfasına yönlendirilir.
///  2) CompleteByTokenAsync: dönüşte sonuç SUNUCUDAN SUNUCUYA sorgulanır; tutar/sepet doğrulanır, sipariş markete iletilir.
///     Sipariş bu arada iptal olduysa veya zaten ödenmişse para otomatik iade edilir.
///  3) ReconcileAsync (arka plan): dönüşü kaybolan ödemeleri sorgular, süresi dolan siparişleri iptal eder.
///  4) ProcessRefundsAsync (arka plan + işlem sonrası): bekleyen iadeleri ödeme kuruluşuna iletir.
/// </summary>
public class PaymentService(AppDbContext db, TxRunner tx, IPaymentGateway gateway, OrderService orders,
    NotificationService notify, IOptions<AppUrlOptions> urls, ILogger<PaymentService> log)
{
    private const int MaxRefundAttempts = 5;
    /// <summary>iyzico ödeme sayfası jetonu 30 dk geçerlidir; bu süreden eski açık deneme artık ödenemez.</summary>
    private static readonly TimeSpan AttemptLifetime = TimeSpan.FromMinutes(32);

    public string PublicUrl => urls.Value.PublicUrl.TrimEnd('/');

    public PaymentConfigDto Config() => new(gateway.IsConfigured, gateway.IsTestMode, gateway.Name);

    // ===================== 1) ÖDEMEYİ BAŞLAT =====================

    public async Task<StartPaymentResponse> StartAsync(long customerId, long orderId, string clientIp)
    {
        if (!gateway.IsConfigured) throw new BusinessException(503, "Online ödeme şu anda kullanılamıyor.");
        var order = await db.Orders.AsNoTracking().Include(o => o.Market)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerUserId == customerId)
            ?? throw BusinessException.NotFound("Sipariş bulunamadı.");
        if (order.Status != OrderStatus.AwaitingPayment || order.PaymentOption != PaymentOption.Online)
            throw BusinessException.Conflict("Bu sipariş için ödeme beklenmiyor.");
        if (order.ExpiresAt <= DateTime.UtcNow)
            throw BusinessException.Conflict("Ödeme süresi doldu. Sipariş iptal edilecek; lütfen yeniden sipariş oluşturun.");

        // Yakın zamanda açılmış ve hâlâ geçerli bir ödeme sayfası varsa onu kullan (çift ödeme riskini azaltır)
        var reuseAfter = DateTime.UtcNow.AddMinutes(-20);
        var open = await db.OrderPayments.AsNoTracking()
            .Where(p => p.OrderId == orderId && p.Status == PaymentAttemptStatus.Initiated && p.PaymentPageUrl != null && p.CreatedAt > reuseAfter)
            .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        if (open != null) return new StartPaymentResponse(open.PaymentPageUrl!, open.IsTest);

        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == customerId);
        var payment = new OrderPayment
        {
            OrderId = order.Id, MarketId = order.MarketId, Provider = PaymentProvider.Iyzico, Method = PaymentMethod.Online,
            Status = PaymentAttemptStatus.Initiated, Amount = order.TotalAmount, IsTest = gateway.IsTestMode,
            ConversationId = Guid.NewGuid().ToString("N"), ClientIp = clientIp
        };
        db.OrderPayments.Add(payment);
        await db.SaveChangesAsync(); // DB transaction'ı dış çağrı sırasında AÇIK TUTULMAZ (stok kilitleri beklemesin)

        var m = order.Market!;
        var address = order.OrderType == OrderType.HomeDelivery
            ? new AddressInfo(order.CustomerNameSnapshot, order.DeliveryCity ?? m.City, $"{order.DeliveryAddressLine}, {order.DeliveryDistrict}/{order.DeliveryCity}")
            : new AddressInfo(order.CustomerNameSnapshot, m.City, $"Gel-Al: {m.Name}, {m.AddressLine}, {m.District}/{m.City}");

        CheckoutInitResult r;
        try
        {
            r = await gateway.InitializeCheckoutAsync(new CheckoutInitRequest(
                payment.ConversationId, order.Id.ToString(), order.TotalAmount, $"MarketGo sipariş {order.OrderNumber}",
                $"{PublicUrl}/api/payments/iyzico/callback",
                new BuyerInfo(user.Id, user.FullName, user.Email ?? "", order.DeliveryPhone ?? user.PhoneNumber, clientIp),
                address));
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Ödeme başlatılamadı (sipariş {OrderId})", order.Id);
            r = new CheckoutInitResult(false, null, null, "Ödeme kuruluşuna ulaşılamadı.");
        }

        var now = DateTime.UtcNow;
        payment.UpdatedAt = now;
        if (!r.Success)
        {
            payment.Status = PaymentAttemptStatus.Failed;
            payment.ErrorMessage = Cut(r.Error, 500);
            payment.CompletedAt = now;
            await db.SaveChangesAsync();
            throw new BusinessException(502, $"Ödeme başlatılamadı: {r.Error} Lütfen tekrar deneyin.");
        }
        payment.ProviderToken = r.Token;
        payment.PaymentPageUrl = r.PageUrl;
        await db.SaveChangesAsync();
        return new StartPaymentResponse(r.PageUrl!, payment.IsTest);
    }

    // ===================== 2) ÖDEME DÖNÜŞÜ =====================

    public async Task<(long? OrderId, PaymentReturn Result)> CompleteByTokenAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return (null, PaymentReturn.Failed);
        var p = await db.OrderPayments.AsNoTracking().FirstOrDefaultAsync(x => x.ProviderToken == token);
        if (p == null) return (null, PaymentReturn.Failed);
        if (p.Status is PaymentAttemptStatus.Succeeded or PaymentAttemptStatus.Refunded) return (p.OrderId, await ResultOfAsync(p));

        CheckoutResult r;
        try { r = await gateway.RetrieveCheckoutAsync(token, p.ConversationId); }
        catch (Exception ex)
        {
            log.LogError(ex, "Ödeme sonucu sorgulanamadı (deneme {Id})", p.Id);
            return (p.OrderId, PaymentReturn.Pending); // arka plan mutabakatı tekrar dener
        }
        return (p.OrderId, await ApplyResultAsync(p.Id, r, finalIfPending: false));
    }

    private async Task<PaymentReturn> ResultOfAsync(OrderPayment p)
    {
        var paidId = await db.Orders.AsNoTracking().Where(o => o.Id == p.OrderId).Select(o => o.PaidPaymentId).FirstAsync();
        return paidId == p.Id ? PaymentReturn.Success : PaymentReturn.Refunded;
    }

    /// <summary>
    /// Doğrulanmış sonucu uygular. Sipariş satırı kilitlenir; böylece aynı anda çalışan iptal/süre aşımı ile yarışmaz.
    /// Daha önce başarısız/süresi dolmuş sayılan bir deneme sonradan başarılı görünürse de işlenir (para alındıysa kaybolmaz).
    /// </summary>
    private async Task<PaymentReturn> ApplyResultAsync(long paymentId, CheckoutResult r, bool finalIfPending)
    {
        if (r.Outcome == CheckoutOutcome.Pending && !finalIfPending) return PaymentReturn.Pending;

        var result = PaymentReturn.Failed;
        long orderIdForRefund = 0;
        await tx.RunAsync(async () =>
        {
            var orderId = await db.OrderPayments.Where(x => x.Id == paymentId).Select(x => x.OrderId).FirstAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM Orders WHERE Id = {orderId} FOR UPDATE");
            var p = await db.OrderPayments.FirstAsync(x => x.Id == paymentId);
            var now = DateTime.UtcNow;

            if (p.Status is PaymentAttemptStatus.Succeeded or PaymentAttemptStatus.Refunded)
            {
                result = await ResultOfAsync(p);
                return;
            }

            if (r.Outcome != CheckoutOutcome.Succeeded)
            {
                if (p.Status == PaymentAttemptStatus.Initiated)
                {
                    p.Status = r.Outcome == CheckoutOutcome.Failed ? PaymentAttemptStatus.Failed : PaymentAttemptStatus.Expired;
                    p.ErrorMessage = Cut(r.Error ?? "Ödeme tamamlanmadı.", 500);
                    p.CompletedAt = now;
                    p.UpdatedAt = now;
                    await db.SaveChangesAsync();
                }
                result = PaymentReturn.Failed;
                return;
            }

            var order = await db.Orders.Detailed().FirstAsync(o => o.Id == orderId);
            p.Status = PaymentAttemptStatus.Succeeded;
            p.ProviderPaymentId = r.ProviderPaymentId;
            p.ProviderTransactionId = r.ProviderTransactionId;
            p.CardLast4 = r.CardLast4;
            p.CardAssociation = Cut(r.CardAssociation, 30);
            p.ErrorMessage = null;
            p.CompletedAt = now;
            p.UpdatedAt = now;
            await db.SaveChangesAsync();

            // Tutar, para birimi ve sepet bizim kaydımızla birebir eşleşmeli
            var matches = r.Price == p.Amount && r.PaidPrice == p.Amount
                          && string.Equals(r.Currency, "TRY", StringComparison.OrdinalIgnoreCase)
                          && r.BasketId == order.Id.ToString();
            if (matches && await orders.AcceptOnlinePaymentAsync(order, p))
            {
                result = PaymentReturn.Success;
                return;
            }

            // Para alındı ama sipariş kabul edilemiyor (iptal/süre aşımı, ikinci ödeme ya da tutarsızlık) → iade
            var why = !matches ? "Ödeme tutarı siparişle eşleşmedi"
                : order.PaymentStatus != PaymentStatus.Unpaid ? "Sipariş için mükerrer ödeme"
                : "Ödeme tamamlandığında sipariş artık geçerli değildi";
            await orders.AddRefundRequestAsync(p, why);
            notify.Add(order.CustomerUserId, order.Id, "Ödemeniz iade ediliyor",
                $"{order.OrderNumber} numaralı sipariş için aldığımız {OrderMessages.Money(p.Amount)} tutarındaki ödeme kabul edilemedi ({why.ToLowerInvariant()}). Tutar kartınıza iade ediliyor.");
            await db.SaveChangesAsync();
            log.LogWarning("Ödeme {PaymentId} kabul edilmedi, iade kuyruğuna alındı: {Why}", p.Id, why);
            orderIdForRefund = order.Id;
            result = PaymentReturn.Refunded;
        });

        if (orderIdForRefund != 0) await ProcessRefundsAsync(orderIdForRefund);
        return result;
    }

    // ===================== 3) MUTABAKAT =====================

    /// <summary>
    /// a) Süresi dolmuş ödeme bekleyen siparişler: açık denemeleri sorgula; ödenmişse kabul et, değilse siparişi iptal et.
    /// b) 32 dk'dan eski açık denemeler (sipariş başka nedenle kapandıysa): sorgula, ödenmişse iade et, değilse süresi doldu say.
    /// </summary>
    public async Task<int> ReconcileAsync(int batchSize = 30)
    {
        var changed = 0;
        var now = DateTime.UtcNow;

        var expiredOrders = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.AwaitingPayment && o.ExpiresAt != null && o.ExpiresAt <= now)
            .OrderBy(o => o.ExpiresAt).Select(o => o.Id).Take(batchSize).ToListAsync();
        foreach (var orderId in expiredOrders)
        {
            try
            {
                var stillOpen = false;
                var attempts = !gateway.IsConfigured ? new List<OrderPayment>() : await db.OrderPayments.AsNoTracking()
                    .Where(p => p.OrderId == orderId && p.Status == PaymentAttemptStatus.Initiated && p.ProviderToken != null).ToListAsync();
                foreach (var a in attempts)
                {
                    var young = a.CreatedAt > now - AttemptLifetime;
                    CheckoutResult r;
                    try { r = await gateway.RetrieveCheckoutAsync(a.ProviderToken!, a.ConversationId); }
                    catch (Exception ex) { log.LogWarning(ex, "Mutabakat sorgusu başarısız (deneme {Id})", a.Id); stillOpen = true; continue; }

                    if (r.Outcome == CheckoutOutcome.Succeeded) { await ApplyResultAsync(a.Id, r, true); changed++; }
                    else if (young) stillOpen = true;            // müşteri hâlâ ödeme sayfasında olabilir
                    else { await ApplyResultAsync(a.Id, r, true); }
                }
                if (stillOpen) continue;

                await tx.RunAsync(async () =>
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM Orders WHERE Id = {orderId} FOR UPDATE");
                    var order = await db.Orders.Detailed().FirstAsync(o => o.Id == orderId);
                    if (order.Status != OrderStatus.AwaitingPayment) return;
                    await orders.SystemCancelAsync(order, "Ödeme süresi içinde tamamlanmadı");
                    changed++;
                });
            }
            catch (BusinessException) { /* eşzamanlı değişiklik: bir sonraki turda tekrar bakılır */ }
            catch (Exception ex) { log.LogError(ex, "Ödeme bekleyen sipariş mutabakatı hatası (sipariş {OrderId})", orderId); }
            db.ChangeTracker.Clear();
        }

        if (!gateway.IsConfigured) return changed;
        var staleBefore = now - AttemptLifetime;
        var stale = await db.OrderPayments.AsNoTracking()
            .Where(p => p.Status == PaymentAttemptStatus.Initiated && p.ProviderToken != null && p.CreatedAt < staleBefore)
            .OrderBy(p => p.CreatedAt).Take(batchSize).ToListAsync();
        foreach (var a in stale)
        {
            try
            {
                var r = await gateway.RetrieveCheckoutAsync(a.ProviderToken!, a.ConversationId);
                await ApplyResultAsync(a.Id, r, finalIfPending: true);
                changed++;
            }
            catch (Exception ex) { log.LogWarning(ex, "Eski ödeme denemesi sorgulanamadı ({Id})", a.Id); }
            db.ChangeTracker.Clear();
        }
        return changed;
    }

    // ===================== 4) İADE =====================

    /// <summary>
    /// Bekleyen iadeleri işler. Her iade, koşullu UPDATE ile "Processing" olarak sahiplenilir (iki işlem aynı iadeyi yapamaz).
    /// Sonucu belirsiz kalan (zaman aşımı) ya da yarıda kalan iade otomatik TEKRARLANMAZ: yönetici kontrolüne düşer.
    /// </summary>
    public async Task<int> ProcessRefundsAsync(long? onlyOrderId = null)
    {
        if (!gateway.IsConfigured) return 0;
        var stuckBefore = DateTime.UtcNow.AddMinutes(-10);
        await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE PaymentRefunds
               SET Status = 'Failed', LastError = 'İşlem yarıda kaldı. Ödeme kuruluşu panelinden kontrol edip yeniden deneyin veya elle iade edildi olarak işaretleyin.',
                   UpdatedAt = UTC_TIMESTAMP(6)
             WHERE Status = 'Processing' AND UpdatedAt < {stuckBefore}");

        var now = DateTime.UtcNow;
        var q = db.PaymentRefunds.AsNoTracking().Where(r => r.Status == RefundStatus.Pending && r.NextAttemptAt <= now);
        if (onlyOrderId != null) q = q.Where(r => r.OrderId == onlyOrderId);
        var ids = await q.OrderBy(r => r.Id).Select(r => r.Id).Take(20).ToListAsync();

        var done = 0;
        foreach (var id in ids)
        {
            // Çağıran (ör. sipariş iptali) iade kaydını aynı DbContext'te Pending olarak eklemiş olabilir. İzlenen bu bayat
            // nesne temizlenmezse aşağıdaki sorgu DB'deki 'Processing' yerine onu döndürür ve sonuç hiç kaydedilmez.
            db.ChangeTracker.Clear();
            try { if (await ProcessOneRefundAsync(id)) done++; }
            catch (Exception ex) { log.LogError(ex, "İade işlenirken hata (#{Id})", id); }
            db.ChangeTracker.Clear();
        }
        return done;
    }

    private async Task<bool> ProcessOneRefundAsync(long id)
    {
        var claimed = await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE PaymentRefunds SET Status = 'Processing', Attempts = Attempts + 1, UpdatedAt = UTC_TIMESTAMP(6)
             WHERE Id = {id} AND Status = 'Pending'");
        if (claimed == 0) return false;

        var refund = await db.PaymentRefunds.AsNoTracking().Include(r => r.Payment).FirstAsync(r => r.Id == id);
        var p = refund.Payment!;
        RefundResult res = string.IsNullOrEmpty(p.ProviderTransactionId)
            ? new RefundResult(false, null, "Ödeme işlem numarası bulunamadı; iade ödeme kuruluşu panelinden yapılmalı.")
            : await gateway.RefundAsync(p.ProviderTransactionId, refund.Amount, $"refund-{refund.Id}", p.ClientIp ?? "127.0.0.1");

        var success = false;
        await tx.RunAsync(async () =>
        {
            var r = await db.PaymentRefunds.FirstAsync(x => x.Id == id);
            if (r.Status != RefundStatus.Processing)
            {
                // Ödeme kuruluşu çağrısı yapıldı ama sonuç yazılamıyor: sessiz kalmasın, yönetici görebilsin.
                log.LogError("İade #{Id} sonucu kaydedilemedi: beklenen durum Processing, bulunan {Status}. Ödeme kuruluşu sonucu: {Success} {Error}",
                    id, r.Status, res.Success, res.Error);
                return;
            }
            var now = DateTime.UtcNow;
            r.UpdatedAt = now;
            if (res.Success)
            {
                await MarkRefundedAsync(r, res.Reference, null, null);
                success = true;
            }
            else if (res.Uncertain || r.Attempts >= MaxRefundAttempts || string.IsNullOrEmpty(p.ProviderTransactionId))
            {
                r.Status = RefundStatus.Failed;
                r.LastError = Cut(res.Uncertain ? $"Sonuç belirsiz: {res.Error} Tekrar denemeden önce ödeme kuruluşu panelinden kontrol edin." : res.Error, 500);
            }
            else
            {
                r.Status = RefundStatus.Pending;
                r.LastError = Cut(res.Error, 500);
                r.NextAttemptAt = now.AddMinutes(r.Attempts switch { 1 => 1, 2 => 5, 3 => 15, _ => 60 });
            }
            await db.SaveChangesAsync();
        });
        return success;
    }

    /// <summary>İadeyi tamamlandı olarak işler; ödeme, sipariş ve müşteri bildirimi aynı transaction'da güncellenir.</summary>
    private async Task MarkRefundedAsync(PaymentRefund r, string? providerRef, long? byUserId, string? note)
    {
        var now = DateTime.UtcNow;
        r.Status = RefundStatus.Succeeded;
        r.ProviderReference = Cut(providerRef, 64);
        r.LastError = null;
        r.CompletedAt = now;
        r.UpdatedAt = now;
        r.ResolvedByUserId = byUserId;
        r.ResolutionNote = Cut(note, 500);

        var p = await db.OrderPayments.FirstAsync(x => x.Id == r.PaymentId);
        p.Status = PaymentAttemptStatus.Refunded;
        p.UpdatedAt = now;
        var order = await db.Orders.FirstAsync(o => o.Id == r.OrderId);
        if (order.PaidPaymentId == p.Id)
        {
            order.PaymentStatus = PaymentStatus.Refunded;
            order.RefundedAt = now;
            order.UpdatedAt = now;
        }
        notify.Add(order.CustomerUserId, order.Id, "İadeniz yapıldı",
            $"{order.OrderNumber} numaralı sipariş için {OrderMessages.Money(r.Amount)} tutarındaki ödemeniz kartınıza iade edildi. " +
            "Tutarın hesabınıza yansıması bankanıza bağlı olarak birkaç iş günü sürebilir." + (p.IsTest ? " (Test ödemesi — gerçek tahsilat yapılmamıştı.)" : ""));
    }

    // ===================== YÖNETİCİ =====================

    public async Task<List<RefundAdminDto>> AdminRefundsAsync(RefundStatus? status)
    {
        var q = db.PaymentRefunds.AsNoTracking().AsQueryable();
        if (status != null) q = q.Where(r => r.Status == status);
        var rows = await q.OrderByDescending(r => r.Id).Take(200)
            .Join(db.Orders, r => r.OrderId, o => o.Id, (r, o) => new { r, o.OrderNumber, o.CustomerNameSnapshot, o.MarketId })
            .Join(db.Markets, x => x.MarketId, m => m.Id, (x, m) => new { x.r, x.OrderNumber, x.CustomerNameSnapshot, MarketName = m.Name })
            .Join(db.OrderPayments, x => x.r.PaymentId, p => p.Id, (x, p) => new { x.r, x.OrderNumber, x.CustomerNameSnapshot, x.MarketName, p.IsTest, p.ProviderPaymentId })
            .ToListAsync();
        return rows.Select(x => new RefundAdminDto(x.r.Id, x.r.OrderId, x.OrderNumber, x.MarketName, x.CustomerNameSnapshot, x.r.Amount,
            x.r.Status.ToString(), x.r.Reason, x.r.Attempts, x.r.LastError, x.IsTest, x.ProviderPaymentId, x.r.ResolutionNote,
            DateTime.SpecifyKind(x.r.CreatedAt, DateTimeKind.Utc),
            x.r.CompletedAt == null ? null : DateTime.SpecifyKind(x.r.CompletedAt.Value, DateTimeKind.Utc))).ToList();
    }

    /// <summary>Başarısız iadeyi yeniden kuyruğa alır ve hemen dener.</summary>
    public async Task RetryRefundAsync(long id)
    {
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE PaymentRefunds SET Status = 'Pending', NextAttemptAt = UTC_TIMESTAMP(6), UpdatedAt = UTC_TIMESTAMP(6)
             WHERE Id = {id} AND Status = 'Failed'");
        if (rows == 0) throw BusinessException.Conflict("Yalnızca başarısız iadeler yeniden denenebilir.");
        var orderId = await db.PaymentRefunds.Where(r => r.Id == id).Select(r => r.OrderId).FirstAsync();
        await ProcessRefundsAsync(orderId);
    }

    /// <summary>İade ödeme kuruluşu panelinden elle yapıldıysa sistemde kapatılır.</summary>
    public Task MarkRefundManualAsync(long id, long adminId, string note) => tx.RunAsync(async () =>
    {
        var r = await db.PaymentRefunds.FirstOrDefaultAsync(x => x.Id == id) ?? throw BusinessException.NotFound("İade bulunamadı.");
        if (r.Status != RefundStatus.Failed) throw BusinessException.Conflict("Yalnızca başarısız iadeler elle kapatılabilir.");
        await MarkRefundedAsync(r, null, adminId, note.Trim());
        await db.SaveChangesAsync();
    });

    private static string? Cut(string? s, int max) => s == null ? null : s.Length <= max ? s : s[..max];
}
