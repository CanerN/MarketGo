using MarketGo.API.Common;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketGo.API.Controllers;

/// <summary>
/// /api/panel/cari, /api/panel/purchases, /api/panel/invoices : yalnızca onaylı market sahibi.
/// Market, istekten DEĞİL token'daki kullanıcıdan çözülür (PanelController ile aynı kural).
/// </summary>
[ApiController]
[Authorize(Roles = RoleNames.MarketOwner)]
[Route("api/panel")]
public class AccountingController(MarketContext ctx, CariService cari, InvoiceService invoices) : ControllerBase
{
    // ---------- Cari hesaplar ----------
    [HttpGet("cari")]
    public async Task<List<CariDto>> CariList([FromQuery] string? q, [FromQuery] CariType? type)
        => await cari.ListAsync(await ctx.MarketIdAsync(), q, type);

    [HttpGet("cari/{id:long}")]
    public async Task<CariStatementDto> CariStatement(long id) => await cari.StatementAsync(await ctx.MarketIdAsync(), id);

    [HttpPost("cari")]
    public async Task<ActionResult<CariDto>> CariCreate(CariRequest r) => StatusCode(201, await cari.CreateAsync(await ctx.MarketIdAsync(), r));

    [HttpPut("cari/{id:long}")]
    public async Task<CariDto> CariUpdate(long id, CariRequest r) => await cari.UpdateAsync(await ctx.MarketIdAsync(), id, r);

    [HttpDelete("cari/{id:long}")]
    public async Task<IActionResult> CariDelete(long id) { await cari.DeleteAsync(await ctx.MarketIdAsync(), id); return NoContent(); }

    /// <summary>Tahsilat, ödeme, borçlandırma veya alacaklandırma.</summary>
    [HttpPost("cari/{id:long}/movements")]
    public async Task<CariStatementDto> CariMovement(long id, CariMovementRequest r)
        => await cari.AddMovementAsync(await ctx.MarketIdAsync(), id, ctx.UserId, r);

    [HttpDelete("cari/{id:long}/movements/{movementId:long}")]
    public async Task<CariStatementDto> CariMovementDelete(long id, long movementId)
        => await cari.DeleteMovementAsync(await ctx.MarketIdAsync(), id, movementId);

    // ---------- Alış ----------
    [HttpPost("purchases")]
    public async Task<ActionResult<InvoiceDto>> PurchaseCreate(PurchaseRequest r)
        => StatusCode(201, await invoices.CreatePurchaseAsync(await ctx.MarketIdAsync(), ctx.UserId, r));

    // ---------- Faturalar ----------
    /// <param name="kind">sale | purchase | boş (hepsi)</param>
    /// <param name="deleted">true: yalnızca silinmiş (iptal) faturalar</param>
    [HttpGet("invoices")]
    public async Task<List<InvoiceListItemDto>> InvoiceList([FromQuery] string? kind, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] long? cariId, [FromQuery] bool deleted = false)
        => await invoices.ListAsync(await ctx.MarketIdAsync(), kind?.ToLowerInvariant(), from?.ToUniversalTime(), to?.ToUniversalTime(), cariId, deleted);

    [HttpGet("invoices/sale/{id:long}")]
    public async Task<InvoiceDto> SaleGet(long id) => await invoices.GetSaleAsync(await ctx.MarketIdAsync(), id);

    [HttpPut("invoices/sale/{id:long}")]
    public async Task<InvoiceDto> SaleUpdate(long id, UpdateSaleRequest r) => await invoices.UpdateSaleAsync(await ctx.MarketIdAsync(), id, ctx.UserId, r);

    [HttpDelete("invoices/sale/{id:long}")]
    public async Task<IActionResult> SaleDelete(long id) { await invoices.DeleteSaleAsync(await ctx.MarketIdAsync(), id, ctx.UserId); return NoContent(); }

    [HttpGet("invoices/purchase/{id:long}")]
    public async Task<InvoiceDto> PurchaseGet(long id) => await invoices.GetPurchaseAsync(await ctx.MarketIdAsync(), id);

    [HttpPut("invoices/purchase/{id:long}")]
    public async Task<InvoiceDto> PurchaseUpdate(long id, PurchaseRequest r) => await invoices.UpdatePurchaseAsync(await ctx.MarketIdAsync(), id, ctx.UserId, r);

    [HttpDelete("invoices/purchase/{id:long}")]
    public async Task<IActionResult> PurchaseDelete(long id) { await invoices.DeletePurchaseAsync(await ctx.MarketIdAsync(), id, ctx.UserId); return NoContent(); }
}
