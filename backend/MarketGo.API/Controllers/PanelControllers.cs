using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Controllers;

/// <summary>
/// /api/panel/* : yalnızca onaylı market sahibi. Market, istekten DEĞİL token'daki kullanıcıdan (DB'de) çözülür.
/// Hiçbir panel uç noktası marketId almaz.
/// </summary>
[ApiController]
[Authorize(Roles = RoleNames.MarketOwner)]
[Route("api/panel")]
public class PanelController(MarketContext ctx, CatalogService catalog, StockService stockSvc, TxRunner tx, AppDbContext db,
    SalesService sales, OrderService orders, ReportService reports, PaymentService payments) : ControllerBase
{
    // ---------- Market bilgisi ----------
    [HttpGet("market")]
    public async Task<ActionResult<object>> MyMarket()
    {
        var m = await ctx.RequireAsync();
        return new
        {
            m.Id, m.Name, m.Phone, m.City, m.District, m.AddressLine, m.IsAcceptingOrders, m.PickupEnabled, m.PendingOrderTimeoutMinutes,
            m.HomeDeliveryEnabled, m.DeliveryFee, m.MinDeliveryOrderAmount, m.DeliveryRadiusKm,
            HasLocation = m.Latitude != 0 || m.Longitude != 0, OnlinePayment = payments.Config(), m.ImageUrl
        };
    }

    /// <summary>Teslimat ayarları. Gel-Al her markette açıktır; eve teslimatı yalnızca kendi kuryesi olan market açar.</summary>
    [HttpPut("market/settings")]
    public async Task<IActionResult> UpdateSettings(MarketSettingsRequest r)
    {
        var id = await ctx.MarketIdAsync();
        var m = await db.Markets.FirstAsync(x => x.Id == id);
        m.HomeDeliveryEnabled = r.HomeDeliveryEnabled;
        m.DeliveryFee = Text.Money(r.DeliveryFee);
        m.MinDeliveryOrderAmount = Text.Money(r.MinDeliveryOrderAmount);
        m.PendingOrderTimeoutMinutes = r.PendingOrderTimeoutMinutes;
        m.DeliveryRadiusKm = Math.Round(r.DeliveryRadiusKm, 2);
        m.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPatch("market/accepting-orders")]
    public async Task<IActionResult> SetAccepting([FromBody] bool value)
    {
        var id = await ctx.MarketIdAsync();
        var m = await db.Markets.FirstAsync(x => x.Id == id);
        m.IsAcceptingOrders = value;
        m.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ---------- Dashboard ----------
    [HttpGet("dashboard")]
    public async Task<DashboardDto> Dashboard() => await reports.DashboardAsync(await ctx.MarketIdAsync());

    // ---------- Ürünler (marketin kendi kataloğu) ----------
    [HttpGet("products")]
    public async Task<List<MarketProductDto>> Products([FromQuery] string? q, [FromQuery] bool onlyCritical = false)
        => await catalog.ListAsync(await ctx.MarketIdAsync(), q, onlyCritical);

    [HttpGet("products/{id:long}")]
    public async Task<MarketProductDto> Product(long id) => await catalog.GetAsync(await ctx.MarketIdAsync(), id);

    [HttpPost("products")]
    public async Task<ActionResult<MarketProductDto>> AddProduct(CreateMarketProductRequest r)
        => StatusCode(201, await catalog.CreateAsync(await ctx.MarketIdAsync(), ctx.UserId, r));

    [HttpPut("products/{id:long}")]
    public async Task<MarketProductDto> UpdateProduct(long id, UpdateMarketProductRequest r)
        => await catalog.UpdateAsync(await ctx.MarketIdAsync(), id, r);

    [HttpPost("products/{id:long}/image"), RequestSizeLimit(CatalogService.MaxImageBytes + 64 * 1024)]
    public async Task<MarketProductDto> UploadImage(long id, IFormFile file)
        => await catalog.SetImageAsync(await ctx.MarketIdAsync(), id, file);

    [HttpDelete("products/{id:long}/image")]
    public async Task<MarketProductDto> RemoveImage(long id) => await catalog.RemoveImageAsync(await ctx.MarketIdAsync(), id);

    [HttpGet("categories")]
    public async Task<List<Category>> Categories() => await db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.SortOrder).ToListAsync();

    // ---------- Stok ----------
    [HttpPost("stock/{marketProductId:long}/in")]
    public async Task<MarketProductDto> StockIn(long marketProductId, StockChangeRequest r)
    {
        var marketId = await ctx.MarketIdAsync();
        var mp = await catalog.GetAsync(marketId, marketProductId); // başka markete ait → 404
        Text.ValidateQuantity(Enum.Parse<UnitType>(mp.Unit), r.Quantity);
        await tx.RunAsync(() => stockSvc.ManualInAsync(marketId, marketProductId, r.Quantity, r.Reason ?? "Manuel giriş", ctx.UserId));
        return await catalog.GetAsync(marketId, marketProductId);
    }

    [HttpPost("stock/{marketProductId:long}/out")]
    public async Task<MarketProductDto> StockOut(long marketProductId, StockChangeRequest r)
    {
        var marketId = await ctx.MarketIdAsync();
        var mp = await catalog.GetAsync(marketId, marketProductId);
        Text.ValidateQuantity(Enum.Parse<UnitType>(mp.Unit), r.Quantity);
        await tx.RunAsync(() => stockSvc.ManualOutAsync(marketId, marketProductId, r.Quantity, r.Reason, ctx.UserId));
        return await catalog.GetAsync(marketId, marketProductId);
    }

    [HttpPost("stock/{marketProductId:long}/adjust")]
    public async Task<MarketProductDto> StockAdjust(long marketProductId, StockAdjustRequest r)
    {
        var marketId = await ctx.MarketIdAsync();
        var mp = await catalog.GetAsync(marketId, marketProductId);
        if (r.TargetQuantity != 0) Text.ValidateQuantity(Enum.Parse<UnitType>(mp.Unit), r.TargetQuantity);
        await tx.RunAsync(() => stockSvc.AdjustAsync(marketId, marketProductId, r.TargetQuantity, r.Reason, ctx.UserId));
        return await catalog.GetAsync(marketId, marketProductId);
    }

    [HttpGet("stock/movements")]
    public async Task<ActionResult<object>> Movements([FromQuery] long? marketProductId, [FromQuery] int page = 1)
    {
        var marketId = await ctx.MarketIdAsync();
        page = Math.Max(page, 1);
        var q = db.StockMovements.AsNoTracking().Where(m => m.MarketId == marketId);
        if (marketProductId != null) q = q.Where(m => m.MarketProductId == marketProductId);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Skip((page - 1) * 30).Take(30)
            .Join(db.MarketProducts.Where(p => p.MarketId == marketId), m => m.MarketProductId, p => p.Id, (m, p) => new { m, p.Name })
            .Select(x => new
            {
                x.m.Id, ProductName = x.Name, MovementType = x.m.MovementType.ToString(), x.m.QuantityChange, x.m.OnHandAfter,
                x.m.Reason, x.m.SaleId, x.m.OrderId, x.m.CreatedAt
            }).ToListAsync();
        return new { items, total, page, pageSize = 30 };
    }

    // ---------- POS ----------
    [HttpPost("sales")]
    public async Task<ActionResult<SaleDto>> CreateSale(CreateSaleRequest r)
        => StatusCode(201, await sales.CreatePosSaleAsync(await ctx.MarketIdAsync(), ctx.UserId, r));

    [HttpGet("sales")]
    public async Task<List<SaleDto>> Sales([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => await sales.ListAsync(await ctx.MarketIdAsync(), from?.ToUniversalTime(), to?.ToUniversalTime());

    // ---------- Siparişler ----------
    [HttpGet("orders")]
    public async Task<List<OrderDto>> Orders([FromQuery] OrderStatus? status)
        => await orders.PanelOrdersAsync(await ctx.MarketIdAsync(), status);

    [HttpPost("orders/{id:long}/approve")]
    public async Task<OrderDto> Approve(long id) => await Act(id, OrderStatus.Approved, new OrderActionRequest());

    [HttpPost("orders/{id:long}/reject")]
    public async Task<OrderDto> Reject(long id, OrderActionRequest r) => await Act(id, OrderStatus.Rejected, r);

    [HttpPost("orders/{id:long}/preparing")]
    public async Task<OrderDto> Preparing(long id) => await Act(id, OrderStatus.Preparing, new OrderActionRequest());

    [HttpPost("orders/{id:long}/ready")]
    public async Task<OrderDto> Ready(long id) => await Act(id, OrderStatus.Ready, new OrderActionRequest());

    /// <summary>Eve teslimat: sipariş kuryeye verildi ("Yolda").</summary>
    [HttpPost("orders/{id:long}/out-for-delivery")]
    public async Task<OrderDto> OutForDelivery(long id, OrderActionRequest r) => await Act(id, OrderStatus.OutForDelivery, r);

    [HttpPost("orders/{id:long}/deliver")]
    public async Task<OrderDto> Deliver(long id, OrderActionRequest r) => await Act(id, OrderStatus.Delivered, r);

    [HttpPost("orders/{id:long}/cancel")]
    public async Task<OrderDto> Cancel(long id, OrderActionRequest r) => await Act(id, OrderStatus.Cancelled, r);

    private async Task<OrderDto> Act(long id, OrderStatus to, OrderActionRequest r)
    {
        var dto = await orders.PanelActionAsync(await ctx.MarketIdAsync(), id, to, ctx.UserId, r);
        if (to is OrderStatus.Rejected or OrderStatus.Cancelled && dto.RefundStatus != null)
        {
            await payments.ProcessRefundsAsync(id); // iade hemen denenir; olmazsa arka planda tekrar denenir
            return await orders.PanelOrderAsync(await ctx.MarketIdAsync(), id);
        }
        return dto;
    }
}
