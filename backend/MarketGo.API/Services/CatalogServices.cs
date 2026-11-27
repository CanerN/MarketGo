using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

public record MarketProductDto(long Id, string? Barcode, string Name, string? BrandName, string? Description,
    long CategoryId, string CategoryName, string Unit, string? ImageUrl,
    decimal SalePrice, decimal? PurchasePrice, decimal CriticalStockLevel, bool IsAvailableForOnlineOrder, bool IsActive,
    decimal OnHand, decimal Reserved, decimal Available, bool IsCritical);

/// <summary>
/// Marketin kendi ürün kataloğu. Ortak katalog ve admin onayı yoktur; market sahibi ürünü doğrudan ekler.
/// Ürünler silinmez, pasife alınır (geçmiş satış/sipariş kayıtları korunur).
/// </summary>
public class CatalogService(AppDbContext db, TxRunner tx, StockService stock, IWebHostEnvironment env)
{
    public const long MaxImageBytes = 2 * 1024 * 1024;
    private const string ImageFolder = "uploads/products";

    // ---------- Ekle ----------
    public Task<MarketProductDto> CreateAsync(long marketId, long userId, CreateMarketProductRequest r) => tx.RunAsync(async () =>
    {
        var (barcode, normalized) = await ValidateAsync(marketId, null, r);
        if (r.InitialStock > 0) Text.ValidateQuantity(r.Unit, r.InitialStock);

        var mp = new MarketProduct { MarketId = marketId };
        Apply(mp, r, barcode, normalized);
        // MVP: her ürün için tek "DEFAULT" parti; ürünle aynı transaction'da açılır
        mp.Batches.Add(new StockBatch { MarketId = marketId, BatchCode = StockService.DefaultBatch });
        db.MarketProducts.Add(mp);
        await db.SaveChangesAsync(); // (MarketId, Barcode) UNIQUE indeksi eşzamanlı eklemeyi de yakalar → 409

        if (r.InitialStock > 0)
            await stock.ManualInAsync(marketId, mp.Id, r.InitialStock, "Başlangıç stoğu", userId);

        return await GetAsync(marketId, mp.Id);
    });

    // ---------- Düzenle ----------
    public Task<MarketProductDto> UpdateAsync(long marketId, long id, UpdateMarketProductRequest r) => tx.RunAsync(async () =>
    {
        var mp = await db.MarketProducts.FirstOrDefaultAsync(m => m.Id == id && m.MarketId == marketId)
            ?? throw BusinessException.NotFound("Ürün bulunamadı.");
        var (barcode, normalized) = await ValidateAsync(marketId, id, r);

        if (mp.Unit != r.Unit && await HasHistoryAsync(marketId, id))
            throw BusinessException.Conflict("Stok hareketi, satışı veya siparişi olan ürünün birimi değiştirilemez. Gerekirse yeni ürün olarak ekleyin.");

        Apply(mp, r, barcode, normalized);
        mp.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetAsync(marketId, id);
    });

    // ---------- Görsel ----------
    public async Task<MarketProductDto> SetImageAsync(long marketId, long id, IFormFile file)
    {
        var mp = await db.MarketProducts.FirstOrDefaultAsync(m => m.Id == id && m.MarketId == marketId)
            ?? throw BusinessException.NotFound("Ürün bulunamadı.");
        if (file.Length == 0) throw BusinessException.BadRequest("Dosya boş.");
        if (file.Length > MaxImageBytes) throw BusinessException.BadRequest("Görsel en fazla 2 MB olabilir.");

        // Uzantıya/Content-Type'a değil dosyanın ilk baytlarına bakılır
        var header = new byte[12];
        await using (var s = file.OpenReadStream()) { _ = await s.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false); }
        var ext = DetectImage(header) ?? throw BusinessException.BadRequest("Yalnızca JPG, PNG veya WEBP görsel yüklenebilir.");

        var dir = Path.Combine(WebRoot(), ImageFolder);
        Directory.CreateDirectory(dir);
        var name = $"{marketId}_{Guid.NewGuid():N}{ext}";
        await using (var fs = File.Create(Path.Combine(dir, name))) await file.CopyToAsync(fs);

        var old = mp.ImageUrl;
        mp.ImageUrl = $"/{ImageFolder}/{name}";
        mp.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        DeleteLocalImage(old);
        return await GetAsync(marketId, id);
    }

    public async Task<MarketProductDto> RemoveImageAsync(long marketId, long id)
    {
        var mp = await db.MarketProducts.FirstOrDefaultAsync(m => m.Id == id && m.MarketId == marketId)
            ?? throw BusinessException.NotFound("Ürün bulunamadı.");
        var old = mp.ImageUrl;
        mp.ImageUrl = null;
        mp.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        DeleteLocalImage(old);
        return await GetAsync(marketId, id);
    }

    // ---------- Okuma ----------
    public async Task<MarketProductDto> GetAsync(long marketId, long id)
    {
        var list = await Query(marketId).Where(x => x.Id == id).ToListAsync();
        return list.Select(ToDto).FirstOrDefault() ?? throw BusinessException.NotFound("Ürün bulunamadı.");
    }

    public async Task<List<MarketProductDto>> ListAsync(long marketId, string? q, bool onlyCritical)
    {
        var query = Query(marketId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var digits = new string(q.Where(char.IsDigit).ToArray());
            var norm = Text.NormalizeName(q);
            query = query.Where(x => x.NormalizedName.Contains(norm) || (digits.Length >= 4 && x.Barcode != null && x.Barcode.Contains(digits)));
        }
        var list = (await query.OrderBy(x => x.Name).Take(500).ToListAsync()).Select(ToDto);
        if (onlyCritical) list = list.Where(d => d.IsCritical);
        return list.ToList();
    }

    // ---------- yardımcılar ----------
    private async Task<(string? Barcode, string Normalized)> ValidateAsync(long marketId, long? selfId, UpdateMarketProductRequest r)
    {
        var barcode = Text.NormalizeBarcode(r.Barcode);
        var normalized = Text.NormalizeName(r.Name);
        if (normalized.Length == 0) throw BusinessException.BadRequest("Ürün adı geçersiz.");
        if (!await db.Categories.AnyAsync(c => c.Id == r.CategoryId && c.IsActive))
            throw BusinessException.BadRequest("Kategori bulunamadı.");
        if (barcode != null && await db.MarketProducts.AnyAsync(m => m.MarketId == marketId && m.Barcode == barcode && m.Id != selfId))
            throw BusinessException.Conflict($"Bu barkod ({barcode}) marketinizde başka bir üründe kayıtlı.");
        return (barcode, normalized);
    }

    private static void Apply(MarketProduct mp, UpdateMarketProductRequest r, string? barcode, string normalized)
    {
        mp.Barcode = barcode;
        mp.Name = r.Name.Trim();
        mp.NormalizedName = normalized;
        mp.BrandName = string.IsNullOrWhiteSpace(r.BrandName) ? null : r.BrandName.Trim();
        mp.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        mp.CategoryId = r.CategoryId;
        mp.Unit = r.Unit;
        mp.SalePrice = Text.Money(r.SalePrice);
        mp.PurchasePrice = r.PurchasePrice == null ? null : Text.Money(r.PurchasePrice.Value);
        mp.CriticalStockLevel = r.CriticalStockLevel;
        mp.IsActive = r.IsActive;
        // Pasif ürün müşteriye gösterilmez; online satış bayrağı da kapatılır
        mp.IsAvailableForOnlineOrder = r.IsActive && r.IsAvailableForOnlineOrder;
    }

    private async Task<bool> HasHistoryAsync(long marketId, long id) =>
        await db.StockMovements.AnyAsync(m => m.MarketId == marketId && m.MarketProductId == id)
        || await db.OrderItems.AnyAsync(i => i.MarketId == marketId && i.MarketProductId == id)
        || await db.SaleItems.AnyAsync(i => i.MarketId == marketId && i.MarketProductId == id);

    private IQueryable<MarketProduct> Query(long marketId) =>
        db.MarketProducts.AsNoTracking().Include(x => x.Category).Include(x => x.Batches).Where(x => x.MarketId == marketId);

    private static MarketProductDto ToDto(MarketProduct x)
    {
        var onHand = x.Batches.Where(b => b.IsActive).Sum(b => b.OnHandQuantity);
        var reserved = x.Batches.Where(b => b.IsActive).Sum(b => b.ReservedQuantity);
        var available = onHand - reserved;
        return new MarketProductDto(x.Id, x.Barcode, x.Name, x.BrandName, x.Description, x.CategoryId, x.Category!.Name, x.Unit.ToString(), x.ImageUrl,
            x.SalePrice, x.PurchasePrice, x.CriticalStockLevel, x.IsAvailableForOnlineOrder, x.IsActive,
            onHand, reserved, available, x.IsActive && available <= x.CriticalStockLevel);
    }

    internal static string? DetectImage(byte[] h)
    {
        if (h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return ".jpg";
        if (h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47) return ".png";
        if (h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') return ".webp";
        return null;
    }

    private string WebRoot() => env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");

    private void DeleteLocalImage(string? url)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith($"/{ImageFolder}/")) return;
        var path = Path.Combine(WebRoot(), ImageFolder, Path.GetFileName(url));
        try { if (File.Exists(path)) File.Delete(path); } catch { /* eski dosya silinemezse kritik değil */ }
    }
}
