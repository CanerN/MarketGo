using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

public record ShopMarketDto(long Id, string Name, string? Description, string City, string District, string AddressLine, string Phone,
    bool IsAcceptingOrders, bool PickupEnabled, bool HomeDeliveryEnabled, double? DistanceKm,
    decimal DeliveryFee = 0, decimal MinDeliveryOrderAmount = 0, decimal DeliveryRadiusKm = 0,
    MarketStatusDto? OpenStatus = null, double? AverageRating = null, int ReviewCount = 0, bool IsFavorite = false, string? ImageUrl = null);
public record ShopProductDto(long MarketProductId, string Name, string? BrandName, long CategoryId, string CategoryName,
    string Unit, decimal Price, decimal Available, string? ImageUrl);
public record ProductSearchDto(long MarketProductId, string Name, string? BrandName, string CategoryName, string Unit, decimal Price,
    decimal Available, string? ImageUrl, long MarketId, string MarketName, string MarketDistrict, double? DistanceKm, bool MarketCanOrder);

public record AdminMarketDto(long Id, string Name, string OwnerName, string OwnerEmail, string Phone, string City, string District,
    string AddressLine, string Status, string? RejectionReason, DateTime CreatedAt);

public class ShopService(AppDbContext db, MarketHoursService hours, ReviewService reviews)
{
    private async Task<List<ShopMarketDto>> EnrichAsync(List<Market> list, List<ShopMarketDto> dtos, long? userId)
    {
        var status = await hours.StatusManyAsync(list);
        var ratings = await reviews.RatingsAsync(list.Select(m => m.Id).ToList());
        var favs = userId == null ? new HashSet<long>()
            : (await db.Favorites.AsNoTracking().Where(f => f.UserId == userId).Select(f => f.MarketId).ToListAsync()).ToHashSet();
        var img = list.ToDictionary(m => m.Id, m => m.ImageUrl);
        return dtos.Select(d =>
        {
            var r = ratings.GetValueOrDefault(d.Id);
            return d with { OpenStatus = status[d.Id], AverageRating = r.Average, ReviewCount = r.Count, IsFavorite = favs.Contains(d.Id), ImageUrl = img[d.Id] };
        }).ToList();
    }

    public async Task<List<ShopMarketDto>> MarketsAsync(double? lat, double? lng, string? search, long? userId = null)
    {
        var q = db.Markets.AsNoTracking().Where(m => m.Status == MarketStatus.Approved);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(m => m.Name.Contains(s) || m.District.Contains(s) || m.City.Contains(s));
        }
        var list = await q.ToListAsync();
        var dtos = list.Select(m => new ShopMarketDto(m.Id, m.Name, m.Description, m.City, m.District, m.AddressLine, m.Phone,
            m.IsAcceptingOrders, m.PickupEnabled, m.HomeDeliveryEnabled,
            lat != null && lng != null ? Math.Round(GeoMath.DistanceKm(lat.Value, lng.Value, (double)m.Latitude, (double)m.Longitude), 2) : null,
            m.DeliveryFee, m.MinDeliveryOrderAmount, m.DeliveryRadiusKm));
        var sorted = (lat != null && lng != null ? dtos.OrderBy(d => d.DistanceKm) : dtos.OrderBy(d => d.Name)).ToList();
        return await EnrichAsync(list, sorted, userId);
    }

    public async Task<ShopMarketDto> MarketAsync(long id, long? userId = null)
    {
        var m = await db.Markets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Status == MarketStatus.Approved)
            ?? throw BusinessException.NotFound("Market bulunamadı.");
        return (await EnrichAsync([m], [ToShop(m)], userId))[0];
    }

    private static ShopMarketDto ToShop(Market m) => new ShopMarketDto(m.Id, m.Name, m.Description, m.City, m.District, m.AddressLine, m.Phone,
            m.IsAcceptingOrders, m.PickupEnabled, m.HomeDeliveryEnabled, null, m.DeliveryFee, m.MinDeliveryOrderAmount, m.DeliveryRadiusKm);

    public async Task<List<ShopProductDto>> ProductsAsync(long marketId, string? search, long? categoryId)
    {
        if (!await db.Markets.AnyAsync(m => m.Id == marketId && m.Status == MarketStatus.Approved))
            throw BusinessException.NotFound("Market bulunamadı.");
        // Müşteri yalnızca aktif VE online siparişe açık ürünleri görür
        var q = db.MarketProducts.AsNoTracking().Include(x => x.Category).Include(x => x.Batches)
            .Where(x => x.MarketId == marketId && x.IsActive && x.IsAvailableForOnlineOrder);
        if (categoryId != null) q = q.Where(x => x.CategoryId == categoryId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var norm = Text.NormalizeName(search);
            q = q.Where(x => x.NormalizedName.Contains(norm));
        }
        var list = await q.OrderBy(x => x.Category!.SortOrder).ThenBy(x => x.Name).Take(500).ToListAsync();
        return list.Select(x => new ShopProductDto(x.Id, x.Name, x.BrandName, x.CategoryId, x.Category!.Name,
            x.Unit.ToString(), x.SalePrice,
            x.Batches.Where(b => b.IsActive).Sum(b => b.OnHandQuantity - b.ReservedQuantity), x.ImageUrl)).ToList();
    }

    public Task<List<Category>> CategoriesAsync() =>
        db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.SortOrder).ToListAsync();

    /// <summary>
    /// Tüm onaylı marketlerde ürün arama (salt okunur). Yalnızca aktif, online siparişe açık ve stoğu olan ürünler.
    /// Konum verilirse yakın marketler önce; sipariş verilebilen (açık) marketler her zaman önce.
    /// </summary>
    public async Task<List<ProductSearchDto>> SearchProductsAsync(string? search, long? categoryId, double? lat, double? lng)
    {
        var norm = string.IsNullOrWhiteSpace(search) ? null : Text.NormalizeName(search);
        if (norm == null && categoryId == null) return [];
        var q = db.MarketProducts.AsNoTracking()
            .Where(p => p.IsActive && p.IsAvailableForOnlineOrder && p.Batches.Any(b => b.IsActive && b.OnHandQuantity - b.ReservedQuantity > 0))
            .Join(db.Markets.Where(m => m.Status == MarketStatus.Approved), p => p.MarketId, m => m.Id, (p, m) => new { p, m });
        if (norm != null) q = q.Where(x => x.p.NormalizedName.Contains(norm));
        if (categoryId != null) q = q.Where(x => x.p.CategoryId == categoryId);
        var rows = await q.OrderBy(x => x.p.Name).Take(300)
            .Select(x => new
            {
                P = x.p, CategoryName = x.p.Category!.Name, Market = x.m,
                Available = x.p.Batches.Where(b => b.IsActive).Sum(b => b.OnHandQuantity - b.ReservedQuantity)
            }).ToListAsync();
        var status = await hours.StatusManyAsync(rows.Select(r => r.Market).DistinctBy(m => m.Id).ToList());
        return rows.Select(r => new ProductSearchDto(r.P.Id, r.P.Name, r.P.BrandName, r.CategoryName, r.P.Unit.ToString(), r.P.SalePrice,
                r.Available, r.P.ImageUrl, r.Market.Id, r.Market.Name, r.Market.District,
                lat != null && lng != null && (r.Market.Latitude != 0 || r.Market.Longitude != 0)
                    ? Math.Round(GeoMath.DistanceKm(lat.Value, lng.Value, (double)r.Market.Latitude, (double)r.Market.Longitude), 2) : null,
                status[r.Market.Id].CanOrder))
            .OrderByDescending(d => d.MarketCanOrder).ThenBy(d => d.DistanceKm ?? double.MaxValue).ThenBy(d => d.Name)
            .Take(60).ToList();
    }
}

public class MarketImageService(AppDbContext db, IWebHostEnvironment env)
{
    private const string Folder = "uploads/markets";
    private string Root() => env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");

    public async Task<string?> SetAsync(long marketId, IFormFile? file)
    {
        var m = await db.Markets.FirstAsync(x => x.Id == marketId);
        var old = m.ImageUrl;
        if (file == null) m.ImageUrl = null;
        else
        {
            if (file.Length == 0) throw BusinessException.BadRequest("Dosya boş.");
            if (file.Length > CatalogService.MaxImageBytes) throw BusinessException.BadRequest("Görsel en fazla 2 MB olabilir.");
            var header = new byte[12];
            await using (var s = file.OpenReadStream()) { _ = await s.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false); }
            var ext = CatalogService.DetectImage(header) ?? throw BusinessException.BadRequest("Yalnızca JPG, PNG veya WEBP görsel yüklenebilir.");
            var dir = Path.Combine(Root(), Folder);
            Directory.CreateDirectory(dir);
            var name = $"{marketId}_{Guid.NewGuid():N}{ext}";
            await using (var fs = File.Create(Path.Combine(dir, name))) await file.CopyToAsync(fs);
            m.ImageUrl = $"/{Folder}/{name}";
        }
        m.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (!string.IsNullOrEmpty(old) && old.StartsWith($"/{Folder}/"))
            try { File.Delete(Path.Combine(Root(), Folder, Path.GetFileName(old))); } catch { /* kritik değil */ }
        return m.ImageUrl;
    }
}

public class AdminService(AppDbContext db)
{
    public async Task<List<AdminMarketDto>> MarketsAsync(MarketStatus? status)
    {
        var q = db.Markets.AsNoTracking().Include(m => m.Owner).AsQueryable();
        if (status != null) q = q.Where(m => m.Status == status);
        var list = await q.OrderByDescending(m => m.CreatedAt).Take(300).ToListAsync();
        return list.Select(m => new AdminMarketDto(m.Id, m.Name, m.Owner!.FullName, m.Owner.Email ?? "", m.Phone, m.City, m.District,
            m.AddressLine, m.Status.ToString(), m.RejectionReason, DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc))).ToList();
    }

    public async Task SetMarketStatusAsync(long marketId, MarketStatus status, long adminId, string? reason)
    {
        var m = await db.Markets.FirstOrDefaultAsync(x => x.Id == marketId) ?? throw BusinessException.NotFound("Market bulunamadı.");
        if (status == MarketStatus.Rejected && string.IsNullOrWhiteSpace(reason))
            throw BusinessException.BadRequest("Red gerekçesi zorunludur.");
        m.Status = status;
        m.RejectionReason = status == MarketStatus.Rejected ? reason : null;
        m.ReviewedByUserId = adminId;
        m.ReviewedAt = DateTime.UtcNow;
        m.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<Category> CreateCategoryAsync(CategoryRequest r)
    {
        var name = r.Name.Trim();
        if (await db.Categories.AnyAsync(c => c.Name == name)) throw BusinessException.Conflict("Bu kategori zaten var.");
        var c = new Category { Name = name, SortOrder = r.SortOrder };
        db.Categories.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<Category> ToggleCategoryAsync(long id)
    {
        var c = await db.Categories.FirstOrDefaultAsync(x => x.Id == id) ?? throw BusinessException.NotFound("Kategori bulunamadı.");
        c.IsActive = !c.IsActive;
        await db.SaveChangesAsync();
        return c;
    }

    public Task<List<Category>> CategoriesAsync() => db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync();
}
