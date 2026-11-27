using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

// ---------- Çıktılar ----------
public record CariDto(long Id, string Name, string Type, string? Phone, string? Email, string? TaxNumber, string? TaxOffice,
    string? Address, string? Note, decimal TotalDebit, decimal TotalCredit, decimal Balance, DateTime CreatedAt);
public record CariMovementDto(long Id, DateTime Date, string Type, decimal Debit, decimal Credit, string? PaymentMethod,
    string? Description, long? PurchaseId, string? InvoiceNo, decimal Balance, bool CanDelete);
public record CariStatementDto(CariDto Cari, List<CariMovementDto> Movements);

public record InvoiceLineDto(long MarketProductId, string Name, string Unit, decimal Quantity, decimal UnitPrice, decimal LineTotal);
public record InvoiceListItemDto(string Kind, long Id, string InvoiceNo, DateTime Date, string Source, string CounterParty,
    long? CariAccountId, string PaymentMethod, decimal TotalAmount, int ItemCount, bool Editable, bool Deleted);
public record InvoiceDto(string Kind, long Id, string InvoiceNo, DateTime Date, string Source, long? CariAccountId, string? CariName,
    string? DocumentNo, string? OrderNumber, string PaymentMethod, string? Note, decimal TotalAmount, bool Editable, bool Deleted,
    DateTime CreatedAt, DateTime? UpdatedAt, DateTime? DeletedAt, List<InvoiceLineDto> Items);

internal static class Acc
{
    public static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
    public static DateTime? Utc(DateTime? d) => d == null ? null : Utc(d.Value);
    public static DateTime In(DateTime? d) => d == null ? DateTime.UtcNow : d.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc) : d.Value.ToUniversalTime();
    public static string SaleNo(long id) => $"S-{id:D6}";
    public static string PurchaseNo(long id) => $"A-{id:D6}";
    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

// =====================================================================
// Cari hesaplar
// =====================================================================
public class CariService(AppDbContext db, TxRunner tx)
{
    public async Task<List<CariDto>> ListAsync(long marketId, string? q, CariType? type)
    {
        var query = db.CariAccounts.AsNoTracking().Where(c => c.MarketId == marketId && !c.IsDeleted);
        if (type != null) query = query.Where(c => c.Type == type || c.Type == CariType.Both);
        if (!string.IsNullOrWhiteSpace(q)) { var s = q.Trim(); query = query.Where(c => c.Name.Contains(s) || (c.Phone != null && c.Phone.Contains(s)) || (c.TaxNumber != null && c.TaxNumber.Contains(s))); }
        var list = await query.OrderBy(c => c.Name).Take(500).ToListAsync();
        var ids = list.Select(c => c.Id).ToList();
        var totals = await db.CariMovements.AsNoTracking().Where(m => m.MarketId == marketId && ids.Contains(m.CariAccountId))
            .GroupBy(m => m.CariAccountId).Select(g => new { g.Key, D = g.Sum(x => x.Debit), C = g.Sum(x => x.Credit) })
            .ToDictionaryAsync(x => x.Key);
        return list.Select(c => totals.TryGetValue(c.Id, out var t) ? ToDto(c, t.D, t.C) : ToDto(c, 0, 0)).ToList();
    }

    public async Task<CariDto> GetAsync(long marketId, long id)
    {
        var c = await Find(marketId, id, tracking: false);
        var t = await db.CariMovements.AsNoTracking().Where(m => m.MarketId == marketId && m.CariAccountId == id)
            .GroupBy(m => 1).Select(g => new { D = g.Sum(x => x.Debit), C = g.Sum(x => x.Credit) }).FirstOrDefaultAsync();
        return ToDto(c, t?.D ?? 0, t?.C ?? 0);
    }

    public async Task<CariDto> CreateAsync(long marketId, CariRequest r)
    {
        var c = new CariAccount { MarketId = marketId };
        Apply(c, r);
        db.CariAccounts.Add(c);
        await db.SaveChangesAsync();
        return ToDto(c, 0, 0);
    }

    public async Task<CariDto> UpdateAsync(long marketId, long id, CariRequest r)
    {
        var c = await Find(marketId, id, tracking: true);
        Apply(c, r);
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetAsync(marketId, id);
    }

    /// <summary>Bakiyesi sıfır olmayan cari silinemez. Silinen cari gizlenir; geçmiş fatura ve hareketleri korunur.</summary>
    public Task DeleteAsync(long marketId, long id) => tx.RunAsync(async () =>
    {
        var dto = await GetAsync(marketId, id);
        if (dto.Balance != 0)
            throw BusinessException.Conflict($"Bakiyesi sıfır olmayan cari silinemez (bakiye: {dto.Balance:N2} ₺). Önce tahsilat/ödeme ile bakiyeyi kapatın.");
        var c = await Find(marketId, id, tracking: true);
        c.IsDeleted = true;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    });

    public async Task<CariStatementDto> StatementAsync(long marketId, long id)
    {
        var cari = await GetAsync(marketId, id);
        var moves = await db.CariMovements.AsNoTracking().Where(m => m.MarketId == marketId && m.CariAccountId == id)
            .OrderBy(m => m.MovementDate).ThenBy(m => m.Id).Take(2000).ToListAsync();
        decimal running = 0;
        var list = new List<CariMovementDto>(moves.Count);
        foreach (var m in moves)
        {
            running += m.Debit - m.Credit;
            list.Add(new CariMovementDto(m.Id, Acc.Utc(m.MovementDate), m.Type.ToString(), m.Debit, m.Credit, m.PaymentMethod?.ToString(),
                m.Description, m.PurchaseId, m.PurchaseId != null ? Acc.PurchaseNo(m.PurchaseId.Value) : null, running, m.PurchaseId == null));
        }
        list.Reverse(); // en yeni üstte
        return new CariStatementDto(cari, list);
    }

    public async Task<CariStatementDto> AddMovementAsync(long marketId, long id, long userId, CariMovementRequest r)
    {
        await Find(marketId, id, tracking: false);
        if (r.Type == CariMovementType.PurchaseInvoice)
            throw BusinessException.BadRequest("Alış faturası hareketi elle girilemez; \"Alış Yap\" sayfasını kullanın.");
        var needsMethod = r.Type is CariMovementType.Collection or CariMovementType.Payment;
        if (needsMethod && r.PaymentMethod == null) throw BusinessException.BadRequest("Ödeme şekli seçilmelidir.");
        if (r.PaymentMethod == PaymentMethod.Online) throw BusinessException.BadRequest("Online ödeme elle seçilemez.");

        var amount = Text.Money(r.Amount);
        var isDebit = r.Type is CariMovementType.Payment or CariMovementType.Debit;
        db.CariMovements.Add(new CariMovement
        {
            MarketId = marketId, CariAccountId = id, Type = r.Type,
            Debit = isDebit ? amount : 0, Credit = isDebit ? 0 : amount,
            PaymentMethod = needsMethod ? r.PaymentMethod : null,
            Description = Acc.Clean(r.Description), MovementDate = Acc.In(r.Date), CreatedByUserId = userId
        });
        await db.SaveChangesAsync();
        return await StatementAsync(marketId, id);
    }

    public async Task<CariStatementDto> DeleteMovementAsync(long marketId, long cariId, long movementId)
    {
        var m = await db.CariMovements.FirstOrDefaultAsync(x => x.Id == movementId && x.MarketId == marketId && x.CariAccountId == cariId)
            ?? throw BusinessException.NotFound("Hareket bulunamadı.");
        if (m.PurchaseId != null)
            throw BusinessException.Conflict("Alış faturasından oluşan hareket buradan silinemez; faturayı \"Faturalar\" sayfasından düzenleyin veya silin.");
        db.CariMovements.Remove(m);
        await db.SaveChangesAsync();
        return await StatementAsync(marketId, cariId);
    }

    public async Task<CariAccount> Find(long marketId, long id, bool tracking)
    {
        var q = tracking ? db.CariAccounts : db.CariAccounts.AsNoTracking();
        return await q.FirstOrDefaultAsync(c => c.Id == id && c.MarketId == marketId && !c.IsDeleted)
            ?? throw BusinessException.NotFound("Cari bulunamadı.");
    }

    private static void Apply(CariAccount c, CariRequest r)
    {
        c.Name = r.Name.Trim();
        c.Type = r.Type;
        c.Phone = Acc.Clean(r.Phone);
        c.Email = Acc.Clean(r.Email);
        c.TaxNumber = Acc.Clean(r.TaxNumber);
        c.TaxOffice = Acc.Clean(r.TaxOffice);
        c.Address = Acc.Clean(r.Address);
        c.Note = Acc.Clean(r.Note);
    }

    private static CariDto ToDto(CariAccount c, decimal d, decimal cr) => new(c.Id, c.Name, c.Type.ToString(), c.Phone, c.Email, c.TaxNumber,
        c.TaxOffice, c.Address, c.Note, d, cr, d - cr, Acc.Utc(c.CreatedAt));
}

// =====================================================================
// Alış faturaları + satış faturası düzenleme/iptal
// =====================================================================
public class InvoiceService(AppDbContext db, TxRunner tx, StockService stock, CariService cari)
{
    // ---------------- Alış ----------------
    public Task<InvoiceDto> CreatePurchaseAsync(long marketId, long userId, PurchaseRequest r) => tx.RunAsync(async () =>
    {
        var acc = await cari.Find(marketId, r.CariAccountId, tracking: false);
        var products = await LoadProductsAsync(marketId, r.Items, existingIds: []);

        var p = new Purchase
        {
            MarketId = marketId, CariAccountId = acc.Id, DocumentNo = Acc.Clean(r.DocumentNo), InvoiceDate = Acc.In(r.InvoiceDate),
            PaymentMethod = r.PaymentMethod, Note = Acc.Clean(r.Note), CreatedByUserId = userId
        };
        p.Items.AddRange(BuildPurchaseItems(marketId, r.Items, products));
        p.TotalAmount = p.Items.Sum(i => i.LineTotal);
        db.Purchases.Add(p);
        await db.SaveChangesAsync();

        foreach (var (pid, q) in Totals(p.Items.Select(i => (i.MarketProductId, i.Quantity))))
            await stock.ApplyInvoiceDeltaAsync(marketId, pid, q, MovementType.Purchase, $"Alış faturası {Acc.PurchaseNo(p.Id)}", userId, products[pid].Name, purchaseId: p.Id);

        await UpdatePurchasePricesAsync(marketId, p.Items);
        await WriteCariMovementsAsync(p, acc.Name, userId);
        return await GetPurchaseAsync(marketId, p.Id);
    });

    public Task<InvoiceDto> UpdatePurchaseAsync(long marketId, long id, long userId, PurchaseRequest r) => tx.RunAsync(async () =>
    {
        var p = await db.Purchases.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.MarketId == marketId && x.DeletedAt == null)
            ?? throw BusinessException.NotFound("Alış faturası bulunamadı.");
        var acc = await cari.Find(marketId, r.CariAccountId, tracking: false);
        var products = await LoadProductsAsync(marketId, r.Items, existingIds: p.Items.Select(i => i.MarketProductId).ToHashSet());

        var oldQty = Totals(p.Items.Select(i => (i.MarketProductId, i.Quantity)));
        var newItems = BuildPurchaseItems(marketId, r.Items, products);
        var newQty = Totals(newItems.Select(i => (i.MarketProductId, i.Quantity)));

        // Stok farkı: alışta yeni − eski (azalan miktar stoktan düşer; satılmışsa 409)
        foreach (var pid in oldQty.Keys.Union(newQty.Keys).OrderBy(x => x))
        {
            var delta = newQty.GetValueOrDefault(pid) - oldQty.GetValueOrDefault(pid);
            var name = products.TryGetValue(pid, out var mp) ? mp.Name : p.Items.First(i => i.MarketProductId == pid).ProductNameSnapshot;
            await stock.ApplyInvoiceDeltaAsync(marketId, pid, delta, MovementType.InvoiceEdit, $"Alış faturası {Acc.PurchaseNo(p.Id)} düzenlendi", userId, name, purchaseId: p.Id);
        }

        db.PurchaseItems.RemoveRange(p.Items);
        p.Items.Clear();
        p.Items.AddRange(newItems);
        p.CariAccountId = acc.Id;
        p.DocumentNo = Acc.Clean(r.DocumentNo);
        p.InvoiceDate = Acc.In(r.InvoiceDate);
        p.PaymentMethod = r.PaymentMethod;
        p.Note = Acc.Clean(r.Note);
        p.TotalAmount = newItems.Sum(i => i.LineTotal);
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await UpdatePurchasePricesAsync(marketId, p.Items);
        await RemoveCariMovementsAsync(p.Id);
        await WriteCariMovementsAsync(p, acc.Name, userId);
        return await GetPurchaseAsync(marketId, p.Id);
    });

    public Task DeletePurchaseAsync(long marketId, long id, long userId) => tx.RunAsync(async () =>
    {
        var p = await db.Purchases.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.MarketId == marketId && x.DeletedAt == null)
            ?? throw BusinessException.NotFound("Alış faturası bulunamadı.");
        foreach (var (pid, q) in Totals(p.Items.Select(i => (i.MarketProductId, i.Quantity))))
            await stock.ApplyInvoiceDeltaAsync(marketId, pid, -q, MovementType.InvoiceCancel, $"Alış faturası {Acc.PurchaseNo(p.Id)} silindi", userId,
                p.Items.First(i => i.MarketProductId == pid).ProductNameSnapshot, purchaseId: p.Id);
        await RemoveCariMovementsAsync(p.Id);
        p.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    });

    public async Task<InvoiceDto> GetPurchaseAsync(long marketId, long id)
    {
        var p = await db.Purchases.AsNoTracking().Include(x => x.Items).Include(x => x.CariAccount)
            .FirstOrDefaultAsync(x => x.Id == id && x.MarketId == marketId) ?? throw BusinessException.NotFound("Alış faturası bulunamadı.");
        return new InvoiceDto("Purchase", p.Id, Acc.PurchaseNo(p.Id), Acc.Utc(p.InvoiceDate), "Purchase", p.CariAccountId, p.CariAccount!.Name,
            p.DocumentNo, null, p.PaymentMethod.ToString(), p.Note, p.TotalAmount, p.DeletedAt == null, p.DeletedAt != null,
            Acc.Utc(p.CreatedAt), Acc.Utc(p.UpdatedAt), Acc.Utc(p.DeletedAt),
            p.Items.OrderBy(i => i.Id).Select(i => new InvoiceLineDto(i.MarketProductId, i.ProductNameSnapshot, i.Unit.ToString(), i.Quantity, i.UnitPrice, i.LineTotal)).ToList());
    }

    // ---------------- Satış faturası ----------------
    public async Task<InvoiceDto> GetSaleAsync(long marketId, long id)
    {
        var s = await db.Sales.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.MarketId == marketId)
            ?? throw BusinessException.NotFound("Satış faturası bulunamadı.");
        var orderNo = s.OrderId == null ? null : await db.Orders.AsNoTracking().Where(o => o.Id == s.OrderId).Select(o => o.OrderNumber).FirstOrDefaultAsync();
        return new InvoiceDto("Sale", s.Id, Acc.SaleNo(s.Id), Acc.Utc(s.SaleDate), s.Source.ToString(), null, null, null, orderNo,
            s.IsTestPayment ? "OnlineTest" : s.PaymentMethod.ToString(), null, s.TotalAmount, s.Source == SaleSource.Pos && s.DeletedAt == null, s.DeletedAt != null,
            Acc.Utc(s.CreatedAt), Acc.Utc(s.UpdatedAt), Acc.Utc(s.DeletedAt),
            s.Items.OrderBy(i => i.Id).Select(i => new InvoiceLineDto(i.MarketProductId, i.ProductNameSnapshot, i.Unit.ToString(), i.Quantity, i.UnitPrice, i.LineTotal)).ToList());
    }

    public Task<InvoiceDto> UpdateSaleAsync(long marketId, long id, long userId, UpdateSaleRequest r) => tx.RunAsync(async () =>
    {
        var s = await LoadEditableSaleAsync(marketId, id);
        var oldItems = s.Items.ToList();
        var products = await LoadProductsAsync(marketId, r.Items, existingIds: oldItems.Select(i => i.MarketProductId).ToHashSet());

        var newItems = r.Items.Select(l =>
        {
            var mp = products[l.MarketProductId];
            Text.ValidateQuantity(mp.Unit, l.Quantity);
            // Maliyet snapshot'ı: ürün faturada zaten varsa eski değer korunur
            var cost = oldItems.FirstOrDefault(o => o.MarketProductId == mp.Id)?.UnitPurchasePrice ?? mp.PurchasePrice;
            return new SaleItem
            {
                MarketId = marketId, MarketProductId = mp.Id, ProductNameSnapshot = mp.Name, Unit = mp.Unit, Quantity = l.Quantity,
                UnitPrice = Text.Money(l.UnitPrice), UnitPurchasePrice = cost, LineTotal = Text.Money(l.Quantity * l.UnitPrice)
            };
        }).ToList();

        var oldQty = Totals(oldItems.Select(i => (i.MarketProductId, i.Quantity)));
        var newQty = Totals(newItems.Select(i => (i.MarketProductId, i.Quantity)));
        // Stok farkı: satışta eski − yeni (artan miktar stoktan düşer)
        foreach (var pid in oldQty.Keys.Union(newQty.Keys).OrderBy(x => x))
        {
            var delta = oldQty.GetValueOrDefault(pid) - newQty.GetValueOrDefault(pid);
            var name = products.TryGetValue(pid, out var mp) ? mp.Name : oldItems.First(i => i.MarketProductId == pid).ProductNameSnapshot;
            await stock.ApplyInvoiceDeltaAsync(marketId, pid, delta, MovementType.InvoiceEdit, $"Satış faturası {Acc.SaleNo(s.Id)} düzenlendi", userId, name, saleId: s.Id);
        }

        db.SaleItems.RemoveRange(oldItems);
        s.Items.Clear();
        s.Items.AddRange(newItems);
        s.TotalAmount = newItems.Sum(i => i.LineTotal);
        if (r.PaymentMethod == PaymentMethod.Online) throw BusinessException.BadRequest("Online ödeme elle seçilemez.");
        s.PaymentMethod = r.PaymentMethod;
        if (r.SaleDate != null) s.SaleDate = Acc.In(r.SaleDate);
        s.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetSaleAsync(marketId, s.Id);
    });

    public Task DeleteSaleAsync(long marketId, long id, long userId) => tx.RunAsync(async () =>
    {
        var s = await LoadEditableSaleAsync(marketId, id);
        foreach (var (pid, q) in Totals(s.Items.Select(i => (i.MarketProductId, i.Quantity))))
            await stock.ApplyInvoiceDeltaAsync(marketId, pid, q, MovementType.InvoiceCancel, $"Satış faturası {Acc.SaleNo(s.Id)} silindi", userId,
                s.Items.First(i => i.MarketProductId == pid).ProductNameSnapshot, saleId: s.Id);
        s.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    });

    // ---------------- Liste ----------------
    public async Task<List<InvoiceListItemDto>> ListAsync(long marketId, string? kind, DateTime? fromUtc, DateTime? toUtc, long? cariId, bool deleted)
    {
        var result = new List<InvoiceListItemDto>();
        if (kind is null or "" or "sale" && cariId == null)
        {
            var q = db.Sales.AsNoTracking().Where(s => s.MarketId == marketId && (deleted ? s.DeletedAt != null : s.DeletedAt == null));
            if (fromUtc != null) q = q.Where(s => s.SaleDate >= fromUtc);
            if (toUtc != null) q = q.Where(s => s.SaleDate < toUtc);
            var sales = await q.OrderByDescending(s => s.SaleDate).Take(300)
                .Select(s => new { s.Id, s.SaleDate, s.Source, s.OrderId, s.PaymentMethod, s.IsTestPayment, s.TotalAmount, s.DeletedAt, Count = s.Items.Count }).ToListAsync();
            var orderIds = sales.Where(x => x.OrderId != null).Select(x => x.OrderId!.Value).ToList();
            var numbers = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
            result.AddRange(sales.Select(s => new InvoiceListItemDto("Sale", s.Id, Acc.SaleNo(s.Id), Acc.Utc(s.SaleDate), s.Source.ToString(),
                s.Source == SaleSource.Online ? $"Online sipariş {(s.OrderId != null && numbers.TryGetValue(s.OrderId.Value, out var n) ? n : "")}".Trim() : "Perakende (POS)",
                null, s.IsTestPayment ? "OnlineTest" : s.PaymentMethod.ToString(), s.TotalAmount, s.Count, s.Source == SaleSource.Pos && s.DeletedAt == null, s.DeletedAt != null)));
        }
        if (kind is null or "" or "purchase")
        {
            var q = db.Purchases.AsNoTracking().Where(p => p.MarketId == marketId && (deleted ? p.DeletedAt != null : p.DeletedAt == null));
            if (fromUtc != null) q = q.Where(p => p.InvoiceDate >= fromUtc);
            if (toUtc != null) q = q.Where(p => p.InvoiceDate < toUtc);
            if (cariId != null) q = q.Where(p => p.CariAccountId == cariId);
            var list = await q.OrderByDescending(p => p.InvoiceDate).Take(300)
                .Select(p => new { p.Id, p.InvoiceDate, p.CariAccountId, CariName = p.CariAccount!.Name, p.DocumentNo, p.PaymentMethod, p.TotalAmount, p.DeletedAt, Count = p.Items.Count }).ToListAsync();
            result.AddRange(list.Select(p => new InvoiceListItemDto("Purchase", p.Id, Acc.PurchaseNo(p.Id), Acc.Utc(p.InvoiceDate), "Purchase",
                p.DocumentNo != null ? $"{p.CariName} · {p.DocumentNo}" : p.CariName, p.CariAccountId, p.PaymentMethod.ToString(), p.TotalAmount, p.Count,
                p.DeletedAt == null, p.DeletedAt != null)));
        }
        return result.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(500).ToList();
    }

    // ---------------- yardımcılar ----------------
    private async Task<Sale> LoadEditableSaleAsync(long marketId, long id)
    {
        var s = await db.Sales.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.MarketId == marketId && x.DeletedAt == null)
            ?? throw BusinessException.NotFound("Satış faturası bulunamadı.");
        if (s.Source != SaleSource.Pos)
            throw BusinessException.Conflict("Online siparişten oluşan satış faturası düzenlenemez veya silinemez; sipariş kaydına bağlıdır.");
        return s;
    }

    /// <summary>Satırlardaki ürünleri yükler. Faturada önceden olmayan ürünler aktif olmalıdır.</summary>
    private async Task<Dictionary<long, MarketProduct>> LoadProductsAsync(long marketId, List<InvoiceLineRequest> lines, HashSet<long> existingIds)
    {
        var ids = lines.Select(l => l.MarketProductId).Distinct().ToList();
        var products = await db.MarketProducts.AsNoTracking().Where(m => m.MarketId == marketId && ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id);
        foreach (var pid in ids)
        {
            if (!products.TryGetValue(pid, out var mp)) throw BusinessException.NotFound("Faturadaki bir ürün bulunamadı.");
            if (!mp.IsActive && !existingIds.Contains(pid)) throw BusinessException.Conflict($"Pasif ürün faturaya eklenemez: {mp.Name}");
        }
        return products;
    }

    private static List<PurchaseItem> BuildPurchaseItems(long marketId, List<InvoiceLineRequest> lines, Dictionary<long, MarketProduct> products) =>
        lines.Select(l =>
        {
            var mp = products[l.MarketProductId];
            Text.ValidateQuantity(mp.Unit, l.Quantity);
            return new PurchaseItem
            {
                MarketId = marketId, MarketProductId = mp.Id, ProductNameSnapshot = mp.Name, Unit = mp.Unit,
                Quantity = l.Quantity, UnitPrice = Text.Money(l.UnitPrice), LineTotal = Text.Money(l.Quantity * l.UnitPrice)
            };
        }).ToList();

    private static Dictionary<long, decimal> Totals(IEnumerable<(long ProductId, decimal Qty)> rows) =>
        rows.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));

    /// <summary>Ürün kartındaki alış fiyatını son alış fiyatıyla günceller (kâr hesabı bunu kullanır).</summary>
    private async Task UpdatePurchasePricesAsync(long marketId, IEnumerable<PurchaseItem> items)
    {
        var last = items.GroupBy(i => i.MarketProductId).ToDictionary(g => g.Key, g => g.Last().UnitPrice);
        var ids = last.Keys.ToList();
        var mps = await db.MarketProducts.Where(m => m.MarketId == marketId && ids.Contains(m.Id)).ToListAsync();
        foreach (var mp in mps) { mp.PurchasePrice = last[mp.Id]; mp.UpdatedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync();
    }

    /// <summary>Fatura → cari alacak. Peşin ödendiyse aynı tutarda ödeme (borç) da yazılır; bakiye değişmez ama ekstrede görünür.</summary>
    private async Task WriteCariMovementsAsync(Purchase p, string cariName, long userId)
    {
        if (p.TotalAmount <= 0) return;
        var no = Acc.PurchaseNo(p.Id);
        db.CariMovements.Add(new CariMovement
        {
            MarketId = p.MarketId, CariAccountId = p.CariAccountId, Type = CariMovementType.PurchaseInvoice, Credit = p.TotalAmount,
            Description = $"Alış faturası {no}{(p.DocumentNo != null ? $" ({p.DocumentNo})" : "")}", MovementDate = p.InvoiceDate, PurchaseId = p.Id, CreatedByUserId = userId
        });
        if (p.PaymentMethod != PurchasePaymentMethod.OpenAccount)
        {
            db.CariMovements.Add(new CariMovement
            {
                MarketId = p.MarketId, CariAccountId = p.CariAccountId, Type = CariMovementType.Payment, Debit = p.TotalAmount,
                PaymentMethod = p.PaymentMethod switch { PurchasePaymentMethod.Cash => PaymentMethod.Cash, PurchasePaymentMethod.Card => PaymentMethod.Card, _ => PaymentMethod.Transfer },
                Description = $"{no} peşin ödeme", MovementDate = p.InvoiceDate, PurchaseId = p.Id, CreatedByUserId = userId
            });
        }
        await db.SaveChangesAsync();
    }

    private async Task RemoveCariMovementsAsync(long purchaseId)
    {
        var moves = await db.CariMovements.Where(m => m.PurchaseId == purchaseId).ToListAsync();
        db.CariMovements.RemoveRange(moves);
        await db.SaveChangesAsync();
    }
}
