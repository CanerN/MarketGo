using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

public static class OrderQueries
{
    /// <summary>DTO için gereken her şey: kalemler, market, ödeme denemeleri ve iadeleri.</summary>
    public static IQueryable<Order> Detailed(this IQueryable<Order> q) =>
        q.Include(o => o.Items).Include(o => o.Market).Include(o => o.Payments).ThenInclude(p => p.Refund).AsSplitQuery();
}

/// <summary>
/// Sipariş durum makinesi.
///
/// Gel-Al:       AwaitingPayment → Pending → Approved → Preparing → Ready ("Teslim almaya hazır") → Delivered
/// Eve teslimat: [AwaitingPayment →] Pending → Approved → Preparing → Ready → OutForDelivery ("Yolda") → Delivered
///
/// Kurallar: Gel-Al yalnızca online ödemeyle verilir; online ödeme tamamlanmadan sipariş markete düşmez.
/// Online ödenmiş sipariş reddedilir/iptal edilirse iade talebi AYNI transaction'da oluşturulur (PaymentRefund),
/// ödeme kuruluşuna çağrı commit'ten sonra PaymentService tarafından yapılır.
/// Stok sipariş oluşurken rezerve edilir, teslimde düşülür, red/iptalde serbest bırakılır.
/// </summary>
public class OrderService(AppDbContext db, StockService stock, TxRunner tx, NotificationService notify, IPaymentGateway gateway,
    MarketHoursService hours)
{
    /// <summary>Online ödemesi bu süre içinde tamamlanmayan sipariş iptal edilir ve stok serbest kalır.</summary>
    public const int PaymentWindowMinutes = 30;

    private static bool CanTransition(Order o, OrderStatus to) => (o.Status, to) switch
    {
        (OrderStatus.AwaitingPayment, OrderStatus.Pending or OrderStatus.Cancelled) => true,
        (OrderStatus.Pending, OrderStatus.Approved or OrderStatus.Rejected or OrderStatus.Cancelled) => true,
        (OrderStatus.Approved, OrderStatus.Preparing or OrderStatus.Cancelled) => true,
        (OrderStatus.Preparing, OrderStatus.Ready or OrderStatus.Cancelled) => true,
        (OrderStatus.Ready, OrderStatus.Cancelled) => true,
        (OrderStatus.Ready, OrderStatus.Delivered) => o.OrderType == OrderType.Pickup,
        (OrderStatus.Ready, OrderStatus.OutForDelivery) => o.OrderType == OrderType.HomeDelivery,
        (OrderStatus.OutForDelivery, OrderStatus.Delivered or OrderStatus.Cancelled) => true,
        _ => false
    };

    public static string Label(OrderStatus s) => s switch
    {
        OrderStatus.AwaitingPayment => "Ödeme bekleniyor",
        OrderStatus.Pending => "Onay bekliyor",
        OrderStatus.Approved => "Onaylandı",
        OrderStatus.Preparing => "Hazırlanıyor",
        OrderStatus.Ready => "Hazır",
        OrderStatus.OutForDelivery => "Yolda",
        OrderStatus.Delivered => "Teslim edildi",
        OrderStatus.Rejected => "Reddedildi",
        OrderStatus.Cancelled => "İptal edildi",
        _ => s.ToString()
    };

    // ===================== MÜŞTERİ =====================

    public Task<OrderDto> CreateAsync(long customerId, CreateOrderRequest req) => tx.RunAsync(async () =>
    {
        // Mükerrer istek (çift tıklama / ağ tekrarı) → mevcut siparişi döndür
        if (!string.IsNullOrWhiteSpace(req.ClientRequestId))
        {
            var existing = await db.Orders.AsNoTracking().Detailed()
                .FirstOrDefaultAsync(o => o.CustomerUserId == customerId && o.ClientRequestId == req.ClientRequestId);
            if (existing != null) return ToDto(existing);
        }

        var market = await db.Markets.AsNoTracking().FirstOrDefaultAsync(m => m.Id == req.MarketId && m.Status == MarketStatus.Approved)
            ?? throw BusinessException.NotFound("Market bulunamadı.");
        // Kapalı / geçici kapalı / sipariş almıyor → yeni sipariş yok (mevcut siparişlerin yönetimi etkilenmez)
        await hours.EnsureCanOrderAsync(market);

        ValidateTypeAndPayment(market, req);
        if (req.PaymentOption == PaymentOption.Online && !gateway.IsConfigured)
            throw new BusinessException(503, "Online ödeme şu anda kullanılamıyor. Lütfen daha sonra tekrar deneyin.");

        // Aynı ürün iki kez gelirse birleştir
        var lines = req.Items.GroupBy(i => i.MarketProductId)
            .Select(g => new LineItemRequest { MarketProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .OrderBy(l => l.MarketProductId).ToList();
        var ids = lines.Select(l => l.MarketProductId).ToList();

        // Fiyat ve ürün bilgisi İSTEMCİDEN DEĞİL sunucudan okunur
        var mps = await db.MarketProducts.AsNoTracking()
            .Where(p => p.MarketId == market.Id && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == customerId);
        var online = req.PaymentOption == PaymentOption.Online;
        var delivery = req.OrderType == OrderType.HomeDelivery;

        CustomerAddress? addr = null;
        if (delivery)
        {
            if (req.DeliveryAddressId is not > 0)
                throw BusinessException.BadRequest("Eve teslimat için kayıtlı adreslerinizden birini seçin. Kayıtlı adresiniz yoksa profilinizden ekleyebilirsiniz.");
            // Adres giriş yapan müşteriye ait olmalı (başkasının adresi → 404)
            addr = await db.Addresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == req.DeliveryAddressId && a.UserId == customerId)
                ?? throw BusinessException.NotFound("Teslimat adresi bulunamadı. Lütfen kayıtlı adreslerinizden birini seçin.");
            var check = AddressService.CheckDelivery(market, addr);
            if (!check.Deliverable) throw BusinessException.Conflict(check.Reason!);
            if (string.IsNullOrWhiteSpace(user.PhoneNumber))
                throw BusinessException.BadRequest("Kuryenin size ulaşabilmesi için önce profilinize telefon numaranızı ekleyin.");
        }
        var order = new Order
        {
            OrderNumber = "TMP" + Guid.NewGuid().ToString("N")[..20],
            MarketId = market.Id,
            CustomerUserId = customerId,
            ClientRequestId = string.IsNullOrWhiteSpace(req.ClientRequestId) ? null : req.ClientRequestId,
            OrderType = req.OrderType,
            // Online ödemeli sipariş, ödeme tamamlanana kadar markete iletilmez
            Status = online ? OrderStatus.AwaitingPayment : OrderStatus.Pending,
            PaymentOption = req.PaymentOption,
            CustomerNameSnapshot = user.FullName,
            CustomerPhoneSnapshot = user.PhoneNumber,
            CustomerNote = string.IsNullOrWhiteSpace(req.CustomerNote) ? null : req.CustomerNote.Trim(),
            // Seçilen adresin KOPYASI: profil adresi sonradan değişse/silinse de sipariş adresi değişmez
            DeliveryAddressId = addr?.Id,
            DeliveryAddressTitle = addr?.Title,
            DeliveryAddressLine = addr == null ? null : AddressService.FullText(addr),
            DeliveryDistrict = addr?.District,
            DeliveryCity = addr?.City,
            DeliveryLatitude = addr?.Latitude,
            DeliveryLongitude = addr?.Longitude,
            DeliveryPhone = delivery ? user.PhoneNumber : null,
            DeliveryFee = delivery ? market.DeliveryFee : 0,
            ExpiresAt = DateTime.UtcNow.AddMinutes(online ? PaymentWindowMinutes : market.PendingOrderTimeoutMinutes)
        };

        var batches = new Dictionary<long, long>(); // marketProductId -> batchId
        foreach (var l in lines)
        {
            if (!mps.TryGetValue(l.MarketProductId, out var mp) || !mp.IsActive || !mp.IsAvailableForOnlineOrder)
                throw BusinessException.Conflict("Sepetteki bir ürün artık satışta değil.");
            Text.ValidateQuantity(mp.Unit, l.Quantity);

            var batch = await stock.ReserveAsync(market.Id, mp.Id, l.Quantity, mp.Name); // atomik; yetersizse 409 ve tümü geri alınır
            batches[mp.Id] = batch.Id;

            order.Items.Add(new OrderItem
            {
                MarketId = market.Id,
                MarketProductId = mp.Id,
                ProductNameSnapshot = mp.Name,
                Unit = mp.Unit,
                Quantity = l.Quantity,
                UnitPrice = mp.SalePrice,
                UnitPurchasePrice = mp.PurchasePrice, // maliyet snapshot'ı (yaklaşık brüt kâr)
                LineTotal = Text.Money(l.Quantity * mp.SalePrice)
            });
        }
        order.SubTotal = order.Items.Sum(i => i.LineTotal);
        order.TotalAmount = order.SubTotal + order.DeliveryFee;
        if (order.SubTotal <= 0) throw BusinessException.BadRequest("Sipariş tutarı 0 olamaz.");
        if (delivery && order.SubTotal < market.MinDeliveryOrderAmount)
            throw BusinessException.BadRequest($"Bu marketin eve teslimat için minimum sepet tutarı {OrderMessages.Money(market.MinDeliveryOrderAmount)}.");

        db.Orders.Add(order);
        await db.SaveChangesAsync();

        order.OrderNumber = $"MG-{DateTime.UtcNow:yyyyMMdd}-{order.Id:D6}";
        foreach (var item in order.Items)
        {
            db.StockReservations.Add(new StockReservation
            {
                MarketId = market.Id,
                MarketProductId = item.MarketProductId,
                OrderItemId = item.Id,
                StockBatchId = batches[item.MarketProductId],
                Quantity = item.Quantity,
                Status = ReservationStatus.Active
            });
        }
        db.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = order.Id, FromStatus = null, ToStatus = order.Status, ChangedByUserId = customerId, ChangedByType = ActorType.Customer });
        if (!online)
        {
            var (t, m) = OrderMessages.NewOrderForMarket(order);
            notify.Add(market.OwnerUserId, order.Id, t, m);
        }
        await db.SaveChangesAsync();

        order.Market = market;
        return ToDto(order);
    });

    private static void ValidateTypeAndPayment(Market market, CreateOrderRequest req)
    {
        if (req.OrderType == OrderType.Pickup)
        {
            if (!market.PickupEnabled) throw BusinessException.Conflict("Bu market şu anda Gel-Al siparişi almıyor.");
            if (req.PaymentOption != PaymentOption.Online)
                throw BusinessException.BadRequest("Gel-Al siparişlerinde ödeme yalnızca uygulama üzerinden online yapılır.");
            return;
        }

        if (!market.HomeDeliveryEnabled) throw BusinessException.Conflict("Bu market eve teslimat hizmeti sunmuyor.");
        if (req.PaymentOption is not (PaymentOption.Online or PaymentOption.CashOnDelivery or PaymentOption.CardOnDelivery))
            throw BusinessException.BadRequest("Eve teslimatta online ödeme, kapıda nakit veya kapıda kart seçilmelidir.");
    }

    public async Task<List<OrderDto>> CustomerOrdersAsync(long customerId)
    {
        var list = await db.Orders.AsNoTracking().Detailed()
            .Where(o => o.CustomerUserId == customerId).OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<OrderDto> CustomerOrderAsync(long customerId, long orderId)
    {
        var o = await db.Orders.AsNoTracking().Detailed()
            .FirstOrDefaultAsync(x => x.Id == orderId && x.CustomerUserId == customerId)
            ?? throw BusinessException.NotFound("Sipariş bulunamadı.");
        return ToDto(o);
    }

    /// <summary>Müşteri, ödeme bekleyen veya henüz onaylanmamış siparişini iptal edebilir. Ödenmişse iade başlatılır.</summary>
    public Task<OrderDto> CustomerCancelAsync(long customerId, long orderId, string? reason) => tx.RunAsync(async () =>
    {
        var order = await db.Orders.Detailed()
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerUserId == customerId)
            ?? throw BusinessException.NotFound("Sipariş bulunamadı.");
        if (order.Status is not (OrderStatus.Pending or OrderStatus.AwaitingPayment))
            throw BusinessException.Conflict("Sipariş onaylandıktan sonra yalnızca market iptal edebilir.");
        await TransitionAsync(order, OrderStatus.Cancelled, customerId, ActorType.Customer,
            string.IsNullOrWhiteSpace(reason) ? "Müşteri iptal etti" : reason.Trim(), null);
        return ToDto(order);
    });

    // ===================== MARKET PANELİ =====================

    public async Task<List<OrderDto>> PanelOrdersAsync(long marketId, OrderStatus? status)
    {
        // Ödemesi tamamlanmamış online siparişler markete gösterilmez
        var q = db.Orders.AsNoTracking().Detailed().Where(o => o.MarketId == marketId && o.Status != OrderStatus.AwaitingPayment);
        if (status != null) q = q.Where(o => o.Status == status);
        var list = await q.OrderByDescending(o => o.CreatedAt).Take(200).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    public async Task<OrderDto> PanelOrderAsync(long marketId, long orderId)
    {
        var o = await db.Orders.AsNoTracking().Detailed()
            .FirstOrDefaultAsync(x => x.Id == orderId && x.MarketId == marketId && x.Status != OrderStatus.AwaitingPayment)
            ?? throw BusinessException.NotFound("Sipariş bulunamadı.");
        return ToDto(o);
    }

    public Task<OrderDto> PanelActionAsync(long marketId, long orderId, OrderStatus to, long userId, OrderActionRequest req)
        => tx.RunAsync(async () =>
        {
            var order = await db.Orders.Detailed()
                .FirstOrDefaultAsync(o => o.Id == orderId && o.MarketId == marketId && o.Status != OrderStatus.AwaitingPayment) // başka marketin siparişi → 404
                ?? throw BusinessException.NotFound("Sipariş bulunamadı.");
            if ((to == OrderStatus.Rejected || to == OrderStatus.Cancelled) && string.IsNullOrWhiteSpace(req.Reason))
                throw BusinessException.BadRequest(to == OrderStatus.Rejected ? "Reddetme gerekçesi zorunludur." : "İptal gerekçesi zorunludur.");
            if (to == OrderStatus.OutForDelivery && !string.IsNullOrWhiteSpace(req.CourierName))
                order.CourierName = req.CourierName.Trim();

            PaymentMethod? collected = null;
            if (to == OrderStatus.Delivered && order.PaymentOption != PaymentOption.Online)
            {
                if (!req.PaymentReceived || req.PaymentMethod is not (PaymentMethod.Cash or PaymentMethod.Card))
                    throw BusinessException.BadRequest("Teslim için ödemenin alındığı onaylanmalı ve ödeme şekli (nakit / kart) seçilmelidir.");
                collected = req.PaymentMethod;
            }
            await TransitionAsync(order, to, userId, ActorType.Market, req.Reason?.Trim(), collected);
            return ToDto(order);
        });

    // ===================== OTOMATİK İPTAL =====================

    /// <summary>Market süresinde onaylamadığı Pending siparişleri iptal eder (ödenmişse iade başlar). Her sipariş ayrı transaction'da.</summary>
    public async Task<int> AutoCancelExpiredAsync(int batchSize = 50)
    {
        var ids = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Pending && o.ExpiresAt != null && o.ExpiresAt <= DateTime.UtcNow)
            .OrderBy(o => o.ExpiresAt).Select(o => o.Id).Take(batchSize).ToListAsync();
        var done = 0;
        foreach (var id in ids)
        {
            try
            {
                await tx.RunAsync(async () =>
                {
                    var order = await db.Orders.Detailed().FirstOrDefaultAsync(o => o.Id == id);
                    if (order == null || order.Status != OrderStatus.Pending) return;
                    await TransitionAsync(order, OrderStatus.Cancelled, null, ActorType.System, "Market siparişi zamanında onaylamadı", null);
                    done++;
                });
            }
            catch (BusinessException) { /* o anda market onayladı/iptal etti: kazanan ilk işlem */ }
            db.ChangeTracker.Clear();
        }
        return done;
    }

    // ===================== ÖDEME SERVİSİ İÇİN (çağıranın transaction'ında) =====================

    /// <summary>Başarılı online ödemeyi siparişe bağlar ve siparişi markete iletir. Sipariş artık ödeme beklemiyorsa false.</summary>
    public async Task<bool> AcceptOnlinePaymentAsync(Order order, OrderPayment payment)
    {
        if (order.Status != OrderStatus.AwaitingPayment || order.PaymentStatus != PaymentStatus.Unpaid) return false;
        var now = DateTime.UtcNow;
        order.PaymentStatus = PaymentStatus.Paid;
        order.PaidAt = now;
        order.PaidPaymentId = payment.Id;
        // Onay süresi ödeme anından başlar
        order.ExpiresAt = now.AddMinutes(order.Market?.PendingOrderTimeoutMinutes ?? 30);
        await TransitionAsync(order, OrderStatus.Pending, order.CustomerUserId, ActorType.Customer, "Online ödeme alındı", null);
        return true;
    }

    /// <summary>Ödeme süresi dolan siparişi sistem adına iptal eder.</summary>
    public Task SystemCancelAsync(Order order, string reason) =>
        TransitionAsync(order, OrderStatus.Cancelled, null, ActorType.System, reason, null);

    /// <summary>Ödeme için tam iade talebi oluşturur (yoksa). Ödeme kuruluşu çağrısı PaymentService'te, commit'ten sonra.</summary>
    public async Task<bool> AddRefundRequestAsync(OrderPayment payment, string reason)
    {
        if (payment.Provider != PaymentProvider.Iyzico || payment.Status != PaymentAttemptStatus.Succeeded) return false;
        if (await db.PaymentRefunds.AnyAsync(r => r.PaymentId == payment.Id)) return false;
        db.PaymentRefunds.Add(new PaymentRefund
        {
            PaymentId = payment.Id,
            OrderId = payment.OrderId,
            Amount = payment.Amount,
            Reason = reason.Length > 500 ? reason[..500] : reason,
            Status = RefundStatus.Pending,
            NextAttemptAt = DateTime.UtcNow
        });
        return true;
    }

    // ===================== DURUM MAKİNESİ =====================

    private async Task TransitionAsync(Order order, OrderStatus to, long? actorId, ActorType actor, string? reason, PaymentMethod? collectedWith)
    {
        if (!CanTransition(order, to))
            throw BusinessException.Conflict($"Sipariş '{Label(order.Status)}' durumundan '{Label(to)}' durumuna geçirilemez.");
        var from = order.Status;

        // 1) Önce durum koşullu güncellenir. Etkilenen satır 0 ise sipariş zaten değişmiştir → stoğa/ödemeye DOKUNULMAZ.
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE Orders SET Status = {to.ToString()}, UpdatedAt = UTC_TIMESTAMP(6)
             WHERE Id = {order.Id} AND Status = {from.ToString()}");
        if (rows == 0) throw BusinessException.Conflict("Sipariş durumu az önce değişti. Lütfen yenileyin.");

        var now = DateTime.UtcNow;
        order.Status = to;
        order.UpdatedAt = now;
        var refundStarted = false;

        switch (to)
        {
            case OrderStatus.Approved: order.ApprovedAt = now; break;
            case OrderStatus.Ready: order.ReadyAt = now; break;
            case OrderStatus.OutForDelivery: order.OutForDeliveryAt = now; break;
            case OrderStatus.Rejected:
                order.RejectionReason = reason;
                await stock.ReleaseOrderReservationsAsync(order.Id, ReleaseReason.Rejected);
                refundStarted = await RefundIfPaidAsync(order, $"Sipariş market tarafından reddedildi: {reason}");
                break;
            case OrderStatus.Cancelled:
                order.CancellationReason = reason;
                order.CancelledAt = now;
                order.CancelledBy = actor;
                await stock.ReleaseOrderReservationsAsync(order.Id, actor switch
                {
                    ActorType.Customer => ReleaseReason.CancelledByCustomer,
                    ActorType.System => ReleaseReason.Expired,
                    _ => ReleaseReason.CancelledByMarket
                });
                refundStarted = await RefundIfPaidAsync(order, $"Sipariş iptal edildi: {reason}");
                break;
            case OrderStatus.Delivered:
                order.DeliveredAt = now;
                PaymentMethod saleMethod;
                var isTest = false;
                if (order.PaymentOption == PaymentOption.Online)
                {
                    if (order.PaymentStatus != PaymentStatus.Paid || order.PaidPaymentId == null)
                        throw BusinessException.Conflict("Online ödemesi alınmamış sipariş teslim edilemez.");
                    var paid = await db.OrderPayments.FirstAsync(p => p.Id == order.PaidPaymentId);
                    saleMethod = PaymentMethod.Online;
                    isTest = paid.IsTest;
                }
                else
                {
                    // Kapıda (veya eski kayıtlarda markette) ödeme: teslimde tahsil edilir ve sisteme kaydedilir
                    var manual = new OrderPayment
                    {
                        OrderId = order.Id, MarketId = order.MarketId, Provider = PaymentProvider.Manual, Method = collectedWith!.Value,
                        Status = PaymentAttemptStatus.Succeeded, Amount = order.TotalAmount, ConversationId = "manual-" + Guid.NewGuid().ToString("N"),
                        RecordedByUserId = actorId, CompletedAt = now
                    };
                    db.OrderPayments.Add(manual);
                    await db.SaveChangesAsync();
                    order.PaymentStatus = PaymentStatus.Paid;
                    order.PaidAt = now;
                    order.PaidByUserId = actorId;
                    order.PaidPaymentId = manual.Id;
                    saleMethod = collectedWith.Value;
                }
                await db.SaveChangesAsync();
                await stock.CommitOrderReservationsAsync(order.Id, actorId ?? 0);
                await CreateOnlineSaleAsync(order, saleMethod, isTest, actorId ?? 0);
                break;
        }

        db.OrderStatusHistory.Add(new OrderStatusHistory
        {
            OrderId = order.Id, FromStatus = from, ToStatus = to, ChangedByUserId = actorId, ChangedByType = actor, Note = reason
        });

        // Bildirimler: müşterinin kendi yaptığı iptal hariç her durum değişikliği müşteriye bildirilir
        var msg = OrderMessages.ForCustomer(order, to, reason, refundStarted);
        if (msg != null && !(to == OrderStatus.Cancelled && actor == ActorType.Customer))
            notify.Add(order.CustomerUserId, order.Id, msg.Value.Title, msg.Value.Message);
        if (from == OrderStatus.AwaitingPayment && to == OrderStatus.Pending && order.Market != null)
        {
            var (t, m) = OrderMessages.NewOrderForMarket(order);
            notify.Add(order.Market.OwnerUserId, order.Id, t, m);
        }
        await db.SaveChangesAsync();
    }

    private async Task<bool> RefundIfPaidAsync(Order order, string reason)
    {
        if (order.PaymentStatus != PaymentStatus.Paid || order.PaidPaymentId == null) return false;
        var payment = await db.OrderPayments.FirstAsync(p => p.Id == order.PaidPaymentId);
        if (!await AddRefundRequestAsync(payment, reason)) return false;
        order.PaymentStatus = PaymentStatus.Refunding;
        return true;
    }

    private async Task CreateOnlineSaleAsync(Order order, PaymentMethod method, bool isTest, long userId)
    {
        // Aynı siparişten ikinci satış: Sales.OrderId UNIQUE + sipariş durum koşulu
        var sale = new Sale
        {
            MarketId = order.MarketId, Source = SaleSource.Online, OrderId = order.Id, IsTestPayment = isTest,
            CreatedByUserId = userId, SaleDate = DateTime.UtcNow, TotalAmount = order.TotalAmount, PaymentMethod = method
        };
        foreach (var i in order.Items)
        {
            sale.Items.Add(new SaleItem
            {
                MarketId = order.MarketId, MarketProductId = i.MarketProductId, ProductNameSnapshot = i.ProductNameSnapshot,
                Unit = i.Unit, Quantity = i.Quantity, UnitPrice = i.UnitPrice,
                UnitPurchasePrice = i.UnitPurchasePrice, // sipariş anı maliyeti
                LineTotal = i.LineTotal
            });
        }
        db.Sales.Add(sale);
        await db.SaveChangesAsync();
    }

    // ===================== DTO =====================

    private static DateTime? U(DateTime? d) => d == null ? null : DateTime.SpecifyKind(d.Value, DateTimeKind.Utc);

    public static OrderDto ToDto(Order o)
    {
        var paid = o.PaidPaymentId == null ? null : o.Payments.FirstOrDefault(p => p.Id == o.PaidPaymentId);
        var lastOnline = o.Payments.Where(p => p.Provider == PaymentProvider.Iyzico).OrderByDescending(p => p.Id).FirstOrDefault();
        var refund = paid?.Refund;
        return new OrderDto
        {
            Id = o.Id, OrderNumber = o.OrderNumber, MarketId = o.MarketId, MarketName = o.Market?.Name ?? "",
            MarketPhone = o.Market?.Phone,
            MarketAddress = o.Market == null ? null : $"{o.Market.AddressLine}, {o.Market.District}/{o.Market.City}",
            Status = o.Status.ToString(), OrderType = o.OrderType.ToString(), PaymentOption = o.PaymentOption.ToString(),
            PaymentStatus = o.PaymentStatus.ToString(), SubTotal = o.SubTotal, DeliveryFee = o.DeliveryFee, TotalAmount = o.TotalAmount,
            CustomerName = o.CustomerNameSnapshot, CustomerPhone = o.CustomerPhoneSnapshot, CustomerNote = o.CustomerNote,
            RejectionReason = o.RejectionReason, CancellationReason = o.CancellationReason, CancelledBy = o.CancelledBy?.ToString(),
            DeliveryAddressTitle = o.DeliveryAddressTitle, DeliveryAddressLine = o.DeliveryAddressLine, DeliveryDistrict = o.DeliveryDistrict, DeliveryCity = o.DeliveryCity,
            DeliveryPhone = o.DeliveryPhone, CourierName = o.CourierName,
            CreatedAt = DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc), ExpiresAt = U(o.ExpiresAt), PaidAt = U(o.PaidAt),
            ReadyAt = U(o.ReadyAt), OutForDeliveryAt = U(o.OutForDeliveryAt), DeliveredAt = U(o.DeliveredAt),
            PaidWith = paid?.Method.ToString(), IsTestPayment = paid?.IsTest ?? (lastOnline?.IsTest ?? false), CardLast4 = paid?.CardLast4,
            LastPaymentError = o.Status == OrderStatus.AwaitingPayment && lastOnline?.Status == PaymentAttemptStatus.Failed ? lastOnline.ErrorMessage : null,
            RefundStatus = refund?.Status.ToString(), RefundAmount = refund?.Amount, RefundedAt = U(refund?.CompletedAt),
            Items = o.Items.Select(i => new OrderItemDto(i.MarketProductId, i.ProductNameSnapshot, i.Unit.ToString(), i.Quantity, i.UnitPrice, i.LineTotal)).ToList()
        };
    }
}
