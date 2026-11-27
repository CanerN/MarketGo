using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

public record SaleDto(long Id, string Source, DateTime SaleDate, decimal TotalAmount, string PaymentMethod, int ItemCount, string? OrderNumber,
    bool IsTestPayment = false);

public class SalesService(AppDbContext db, StockService stock, TxRunner tx)
{
    public Task<SaleDto> CreatePosSaleAsync(long marketId, long userId, CreateSaleRequest req) => tx.RunAsync(async () =>
    {
        if (req.PaymentMethod == PaymentMethod.Online)
            throw BusinessException.BadRequest("Kasada online ödeme seçilemez; nakit, kart veya havale seçin.");
        var lines = req.Items.GroupBy(i => i.MarketProductId)
            .Select(g => new LineItemRequest { MarketProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .OrderBy(l => l.MarketProductId).ToList(); // hep aynı kilit sırası
        var ids = lines.Select(l => l.MarketProductId).ToList();
        var mps = await db.MarketProducts.AsNoTracking()
            .Where(p => p.MarketId == marketId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        var sale = new Sale { MarketId = marketId, Source = SaleSource.Pos, CreatedByUserId = userId, SaleDate = DateTime.UtcNow, PaymentMethod = req.PaymentMethod };
        foreach (var l in lines)
        {
            if (!mps.TryGetValue(l.MarketProductId, out var mp) || !mp.IsActive)
                throw BusinessException.NotFound("Ürün bulunamadı veya satışta değil.");
            Text.ValidateQuantity(mp.Unit, l.Quantity);
            sale.Items.Add(new SaleItem
            {
                MarketId = marketId, MarketProductId = mp.Id, ProductNameSnapshot = mp.Name, Unit = mp.Unit,
                Quantity = l.Quantity, UnitPrice = mp.SalePrice, UnitPurchasePrice = mp.PurchasePrice,
                LineTotal = Text.Money(l.Quantity * mp.SalePrice)
            });
        }
        sale.TotalAmount = sale.Items.Sum(i => i.LineTotal);
        db.Sales.Add(sale);
        await db.SaveChangesAsync();

        foreach (var item in sale.Items.OrderBy(i => i.MarketProductId))
            await stock.SellAsync(marketId, item.MarketProductId, item.Quantity, sale.Id, userId, item.ProductNameSnapshot);

        return new SaleDto(sale.Id, "Pos", sale.SaleDate, sale.TotalAmount, sale.PaymentMethod.ToString(), sale.Items.Count, null);
    });

    public async Task<List<SaleDto>> ListAsync(long marketId, DateTime? fromUtc, DateTime? toUtc)
    {
        var q = db.Sales.AsNoTracking().Where(s => s.MarketId == marketId && s.DeletedAt == null);
        if (fromUtc != null) q = q.Where(s => s.SaleDate >= fromUtc);
        if (toUtc != null) q = q.Where(s => s.SaleDate < toUtc);
        var list = await q.OrderByDescending(s => s.SaleDate).Take(200)
            .Select(s => new { s.Id, s.Source, s.SaleDate, s.TotalAmount, s.PaymentMethod, Count = s.Items.Count, s.OrderId, s.IsTestPayment }).ToListAsync();
        var orderIds = list.Where(x => x.OrderId != null).Select(x => x.OrderId!.Value).ToList();
        var numbers = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        return list.Select(x => new SaleDto(x.Id, x.Source.ToString(), DateTime.SpecifyKind(x.SaleDate, DateTimeKind.Utc), x.TotalAmount,
            x.PaymentMethod.ToString(), x.Count, x.OrderId != null && numbers.TryGetValue(x.OrderId.Value, out var n) ? n : null, x.IsTestPayment)).ToList();
    }
}

public record DayPoint(string Date, decimal Revenue);
public record TopProduct(string Name, decimal Quantity, decimal Revenue);
public record DashboardDto(
    decimal TodayRevenue, int TodaySaleCount, int TodayOrderCount, int PendingOrders, int CriticalStockCount,
    decimal Last30DaysRevenue, decimal? Last30DaysApproxGrossProfit, int Last30DaysItemsMissingCost,
    List<DayPoint> Last7Days, List<TopProduct> TopProducts, List<MarketProductDto> CriticalProducts,
    decimal Last30DaysTestPaymentTotal = 0);

public class ReportService(AppDbContext db, CatalogService catalog)
{
    private static readonly TimeSpan Tr = TimeSpan.FromHours(3); // Türkiye UTC+3 (yaz/kış saati uygulaması yok)

    public async Task<DashboardDto> DashboardAsync(long marketId)
    {
        var nowTr = DateTime.UtcNow + Tr;
        var todayStartUtc = nowTr.Date - Tr;
        var from7 = todayStartUtc.AddDays(-6);
        var from30 = todayStartUtc.AddDays(-29);

        // İptal edilen (silinen) faturalar raporlara girmez
        // Test ortamındaki online ödemeler gerçek tahsilat değildir → ciro/kâr hesaplarına girmez
        var sales7 = await db.Sales.AsNoTracking().Where(s => s.MarketId == marketId && s.DeletedAt == null && !s.IsTestPayment && s.SaleDate >= from7)
            .Select(s => new { s.SaleDate, s.TotalAmount }).ToListAsync();
        var todaySales = sales7.Where(s => s.SaleDate >= todayStartUtc).ToList();

        var days = Enumerable.Range(0, 7).Select(i => todayStartUtc.AddDays(-6 + i)).Select(d => new DayPoint(
            (d + Tr).ToString("dd.MM"),
            sales7.Where(s => s.SaleDate >= d && s.SaleDate < d.AddDays(1)).Sum(s => s.TotalAmount))).ToList();

        var items30 = await db.SaleItems.AsNoTracking()
            .Where(i => i.MarketId == marketId && db.Sales.Any(s => s.Id == i.SaleId && s.MarketId == marketId && s.DeletedAt == null && !s.IsTestPayment && s.SaleDate >= from30))
            .Select(i => new { i.ProductNameSnapshot, i.Quantity, i.LineTotal, i.UnitPurchasePrice }).ToListAsync();

        // Ciro, bugünkü ve 7 günlük ciroyla aynı tanımla hesaplanır: satış toplamı (eve teslimat ücreti dahil).
        // Kâr ve en çok satanlar ise ürün satırlarından hesaplanır (teslimat ücreti bir ürün değildir).
        var revenue30 = await db.Sales.AsNoTracking()
            .Where(s => s.MarketId == marketId && s.DeletedAt == null && !s.IsTestPayment && s.SaleDate >= from30)
            .SumAsync(s => (decimal?)s.TotalAmount) ?? 0;
        var withCost = items30.Where(i => i.UnitPurchasePrice != null).ToList();
        decimal? profit = withCost.Count == 0 ? null : withCost.Sum(i => i.LineTotal - i.Quantity * i.UnitPurchasePrice!.Value);
        var top = items30.GroupBy(i => i.ProductNameSnapshot)
            .Select(g => new TopProduct(g.Key, g.Sum(x => x.Quantity), g.Sum(x => x.LineTotal)))
            .OrderByDescending(t => t.Revenue).Take(5).ToList();

        var todayOrders = await db.Orders.CountAsync(o => o.MarketId == marketId && o.Status != OrderStatus.AwaitingPayment && o.CreatedAt >= todayStartUtc);
        var pending = await db.Orders.CountAsync(o => o.MarketId == marketId && o.Status == OrderStatus.Pending);
        var testTotal = await db.Sales.Where(s => s.MarketId == marketId && s.DeletedAt == null && s.IsTestPayment && s.SaleDate >= from30)
            .SumAsync(s => (decimal?)s.TotalAmount) ?? 0;
        var critical = await catalog.ListAsync(marketId, null, true);

        return new DashboardDto(todaySales.Sum(s => s.TotalAmount), todaySales.Count, todayOrders, pending, critical.Count,
            revenue30, profit, items30.Count - withCost.Count, days, top, critical.Take(8).ToList(), testTotal);
    }
}
