using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

/// <summary>
/// Stok işlemleri. TÜM metodlar çağıran tarafından açılmış bir transaction içinde çalışmalıdır (TxRunner).
/// Stok değişimleri "oku-kontrol et-yaz" yerine tek atomik UPDATE ... WHERE koşuluyla yapılır.
/// </summary>
public class StockService(AppDbContext db)
{
    public const string DefaultBatch = "DEFAULT";

    public async Task<StockBatch> GetDefaultBatchAsync(long marketId, long marketProductId)
    {
        return await db.StockBatches.AsNoTracking()
            .FirstOrDefaultAsync(b => b.MarketId == marketId && b.MarketProductId == marketProductId && b.BatchCode == DefaultBatch)
            ?? throw BusinessException.NotFound("Ürün stok kaydı bulunamadı.");
    }

    /// <summary>Kullanılabilir stok yeterliyse rezerve eder. Yetersizse 409 fırlatır. Parti Id'sini döner.</summary>
    public async Task<StockBatch> ReserveAsync(long marketId, long marketProductId, decimal qty, string productName)
    {
        var batch = await GetDefaultBatchAsync(marketId, marketProductId);
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE StockBatches
               SET ReservedQuantity = ReservedQuantity + {qty}, UpdatedAt = UTC_TIMESTAMP(6)
             WHERE Id = {batch.Id} AND MarketId = {marketId}
               AND OnHandQuantity - ReservedQuantity >= {qty}");
        if (rows == 0) throw BusinessException.Conflict($"Yetersiz stok: {productName}");
        return batch;
    }

    public async Task ManualInAsync(long marketId, long marketProductId, decimal qty, string? reason, long userId)
    {
        var batch = await GetDefaultBatchAsync(marketId, marketProductId);
        await ApplyAsync(marketId, batch, +qty, false, MovementType.ManualIn, reason, userId, null, null, null);
    }

    public async Task ManualOutAsync(long marketId, long marketProductId, decimal qty, string? reason, long userId)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw BusinessException.BadRequest("Stok çıkışı için neden zorunludur.");
        var batch = await GetDefaultBatchAsync(marketId, marketProductId);
        await ApplyAsync(marketId, batch, -qty, false, MovementType.ManualOut, reason, userId, null, null, null);
    }

    public async Task AdjustAsync(long marketId, long marketProductId, decimal target, string reason, long userId)
    {
        var def = await GetDefaultBatchAsync(marketId, marketProductId);
        // Satırı kilitle, farkı kilit altında hesapla
        var locked = (await db.StockBatches
            .FromSqlInterpolated($"SELECT * FROM StockBatches WHERE Id = {def.Id} AND MarketId = {marketId} FOR UPDATE")
            .AsNoTracking().ToListAsync()).Single();
        if (target < locked.ReservedQuantity)
            throw BusinessException.Conflict($"Hedef miktar rezerve edilen miktarın ({locked.ReservedQuantity}) altında olamaz.");
        var delta = target - locked.OnHandQuantity;
        if (delta == 0) throw BusinessException.BadRequest("Hedef miktar mevcut stokla aynı.");
        await ApplyAsync(marketId, locked, delta, false, MovementType.Adjustment, reason, userId, null, null, null);
    }

    public async Task SellAsync(long marketId, long marketProductId, decimal qty, long saleId, long userId, string productName)
    {
        var batch = await GetDefaultBatchAsync(marketId, marketProductId);
        try
        {
            await ApplyAsync(marketId, batch, -qty, false, MovementType.PosSale, null, userId, saleId, null, null);
        }
        catch (BusinessException ex) when (ex.StatusCode == 409)
        {
            throw BusinessException.Conflict($"Yetersiz stok: {productName}");
        }
    }

    /// <summary>
    /// Fatura kaynaklı stok değişimi (alış, fatura düzenleme/iptal). delta &gt; 0 stok artırır, &lt; 0 azaltır.
    /// Azaltmada rezerve edilmiş stoğa dokunulmaz; yetersizse ürün adıyla 409 fırlatır.
    /// </summary>
    public async Task ApplyInvoiceDeltaAsync(long marketId, long marketProductId, decimal delta, MovementType type, string reason,
        long userId, string productName, long? saleId = null, long? purchaseId = null)
    {
        if (delta == 0) return;
        var batch = await GetDefaultBatchAsync(marketId, marketProductId);
        try
        {
            await ApplyAsync(marketId, batch, delta, false, type, reason, userId, saleId, null, null, purchaseId);
        }
        catch (BusinessException ex) when (ex.StatusCode == 409)
        {
            throw BusinessException.Conflict($"Yetersiz stok: {productName}. Bu işlem için {-delta:0.###} birim stok gerekiyor (rezerve stok kullanılamaz).");
        }
    }

    /// <summary>Siparişin Active rezervasyonlarını serbest bırakır. Rezervasyon durumu ve parti sayacı aynı transaction'da değişir.</summary>
    public async Task ReleaseOrderReservationsAsync(long orderId, ReleaseReason reason)
    {
        var active = await db.StockReservations.AsNoTracking()
            .Where(r => r.OrderItem!.OrderId == orderId && r.Status == ReservationStatus.Active)
            .ToListAsync();
        foreach (var r in active.OrderBy(x => x.StockBatchId))
        {
            var rows = await db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE StockReservations
                   SET Status = 'Released', ReleaseReason = {reason.ToString()}, ResolvedAt = UTC_TIMESTAMP(6)
                 WHERE Id = {r.Id} AND Status = 'Active'");
            if (rows != 1) continue; // başkası zaten çözmüş, stoğa dokunma
            var b = await db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE StockBatches
                   SET ReservedQuantity = ReservedQuantity - {r.Quantity}, UpdatedAt = UTC_TIMESTAMP(6)
                 WHERE Id = {r.StockBatchId} AND ReservedQuantity >= {r.Quantity}");
            if (b != 1) throw new InvalidOperationException("Rezerv sayacı tutarsız (serbest bırakma).");
        }
    }

    /// <summary>Teslimde: Active rezervasyonları Committed yapar, OnHand ve Reserved'i birlikte düşer, hareket yazar.</summary>
    public async Task CommitOrderReservationsAsync(long orderId, long userId)
    {
        var active = await db.StockReservations.AsNoTracking()
            .Where(r => r.OrderItem!.OrderId == orderId && r.Status == ReservationStatus.Active)
            .ToListAsync();
        var itemCount = await db.OrderItems.CountAsync(i => i.OrderId == orderId);
        if (active.Count != itemCount) throw BusinessException.Conflict("Sipariş stok rezervasyonları tutarsız veya zaten işlenmiş.");

        foreach (var r in active.OrderBy(x => x.StockBatchId))
        {
            var rows = await db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE StockReservations SET Status = 'Committed', ResolvedAt = UTC_TIMESTAMP(6)
                 WHERE Id = {r.Id} AND Status = 'Active'");
            if (rows != 1) throw BusinessException.Conflict("Rezervasyon zaten işlenmiş.");
            var batch = new StockBatch { Id = r.StockBatchId, MarketProductId = r.MarketProductId };
            await ApplyAsync(r.MarketId, batch, -r.Quantity, true, MovementType.OrderDelivery, null, userId, null, orderId, r.Id);
        }
    }

    // ---- çekirdek ----
    private async Task ApplyAsync(long marketId, StockBatch batch, decimal delta, bool consumeReservation,
        MovementType type, string? reason, long? userId, long? saleId, long? orderId, long? reservationId, long? purchaseId = null)
    {
        int rows;
        if (delta > 0)
        {
            rows = await db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE StockBatches SET OnHandQuantity = OnHandQuantity + {delta}, UpdatedAt = UTC_TIMESTAMP(6)
                 WHERE Id = {batch.Id} AND MarketId = {marketId}");
        }
        else
        {
            var q = -delta;
            rows = consumeReservation
                ? await db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE StockBatches
                       SET OnHandQuantity = OnHandQuantity - {q}, ReservedQuantity = ReservedQuantity - {q}, UpdatedAt = UTC_TIMESTAMP(6)
                     WHERE Id = {batch.Id} AND MarketId = {marketId} AND ReservedQuantity >= {q} AND OnHandQuantity >= {q}")
                : await db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE StockBatches SET OnHandQuantity = OnHandQuantity - {q}, UpdatedAt = UTC_TIMESTAMP(6)
                     WHERE Id = {batch.Id} AND MarketId = {marketId} AND OnHandQuantity - ReservedQuantity >= {q}");
        }
        if (rows == 0) throw BusinessException.Conflict("Yetersiz stok.");

        var after = await db.StockBatches.AsNoTracking().Where(b => b.Id == batch.Id).Select(b => b.OnHandQuantity).FirstAsync();
        db.StockMovements.Add(new StockMovement
        {
            MarketId = marketId,
            MarketProductId = batch.MarketProductId,
            StockBatchId = batch.Id,
            MovementType = type,
            QuantityChange = delta,
            OnHandAfter = after,
            Reason = reason,
            SaleId = saleId,
            PurchaseId = purchaseId,
            OrderId = orderId,
            StockReservationId = reservationId,
            CreatedByUserId = userId
        });
        await db.SaveChangesAsync();
    }
}
