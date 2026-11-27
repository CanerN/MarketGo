using System.ComponentModel.DataAnnotations;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

// ===================== FAVORİLER =====================

public class AddFavoriteRequest { [Range(1, long.MaxValue)] public long MarketId { get; set; } }

public record FavoriteDto(long MarketId, string Name, string? ImageUrl, string City, string District, string AddressLine,
    MarketStatusDto Status, double? AverageRating, int ReviewCount, double? DistanceKm, bool CanOrder, DateTime AddedAt);

/// <summary>Favoriler kullanıcı hesabına bağlıdır; her işlem yalnızca giriş yapan kullanıcının kayıtlarına uygulanır.</summary>
public class FavoriteService(AppDbContext db, MarketHoursService hours, ReviewService reviews)
{
    public async Task<List<FavoriteDto>> ListAsync(long userId, double? lat, double? lng)
    {
        var favs = await db.Favorites.AsNoTracking().Include(f => f.Market).Where(f => f.UserId == userId)
            .OrderByDescending(f => f.CreatedAt).ToListAsync();
        var markets = favs.Select(f => f.Market!).ToList();
        var status = await hours.StatusManyAsync(markets);
        var ratings = await reviews.RatingsAsync(markets.Select(m => m.Id).ToList());
        return favs.Select(f =>
        {
            var m = f.Market!;
            var r = ratings.GetValueOrDefault(m.Id);
            return new FavoriteDto(m.Id, m.Name, m.ImageUrl, m.City, m.District, m.AddressLine, status[m.Id], r.Average, r.Count,
                lat != null && lng != null && (m.Latitude != 0 || m.Longitude != 0)
                    ? Math.Round(GeoMath.DistanceKm(lat.Value, lng.Value, (double)m.Latitude, (double)m.Longitude), 2) : null,
                status[m.Id].CanOrder, DateTime.SpecifyKind(f.CreatedAt, DateTimeKind.Utc));
        }).ToList();
    }

    /// <summary>İdempotent: market zaten favorideyse yeni kayıt açılmaz (UNIQUE (UserId, MarketId) eşzamanlı istekleri de engeller).</summary>
    public async Task AddAsync(long userId, long marketId)
    {
        if (!await db.Markets.AnyAsync(m => m.Id == marketId && m.Status == MarketStatus.Approved))
            throw BusinessException.NotFound("Market bulunamadı.");
        if (await db.Favorites.AnyAsync(f => f.UserId == userId && f.MarketId == marketId)) return;
        db.Favorites.Add(new Favorite { UserId = userId, MarketId = marketId });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (TxRunner.IsDuplicateKey(ex)) { /* aynı anda gelen ikinci istek: kayıt zaten var */ }
    }

    public Task RemoveAsync(long userId, long marketId) =>
        db.Favorites.Where(f => f.UserId == userId && f.MarketId == marketId).ExecuteDeleteAsync();

    public async Task<HashSet<long>> IdsAsync(long userId) =>
        (await db.Favorites.AsNoTracking().Where(f => f.UserId == userId).Select(f => f.MarketId).ToListAsync()).ToHashSet();
}

// ===================== YORUMLAR =====================

public class ReviewRequest
{
    [Range(1, 5, ErrorMessage = "Puan 1 ile 5 arasında olmalıdır.")] public int Rating { get; set; }
    [StringLength(500, ErrorMessage = "Yorum en fazla 500 karakter olabilir.")] public string? Comment { get; set; }
}

public class ReviewVisibilityRequest
{
    public bool IsVisible { get; set; }
    /// <summary>Gizlemede zorunlu: ReviewService.ModerationRules'dan biri.</summary>
    [StringLength(100)] public string? Rule { get; set; }
    [StringLength(200)] public string? Note { get; set; }
}

public record ReviewDto(long Id, long OrderId, string? OrderNumber, int Rating, string? Comment, string CustomerName, DateTime CreatedAt,
    DateTime UpdatedAt, bool Edited, bool IsVisible, string? HiddenReason, bool IsDeleted, string? MarketName = null);
public record ReviewSummaryDto(double? Average, int Count, int[] Distribution, List<ReviewDto> Items, int Total, int Page, int PageSize);
public record ReviewAuditDto(string Action, string ActorType, int? OldRating, string? OldComment, int? NewRating, string? NewComment, string? Note, DateTime CreatedAt);

/// <summary>
/// Değerlendirme kuralları:
///  • Yalnızca sipariş sahibi, yalnızca TESLİM EDİLMİŞ (Delivered) siparişi için; sipariş başına bir değerlendirme.
///  • Market sahibi kendi marketini değerlendiremez.
///  • Müşteri yalnızca kendi yorumunu düzenler/siler (silme fiziksel değil). Market sahibi yorum silemez/puan değiştiremez.
///  • Yönetici, açık moderasyon kurallarına göre gizler/gösterir. Her değişiklik ReviewAudits'e yazılır.
///  • Ortalama: yalnızca görünür ve silinmemiş yorumlar.
/// </summary>
public class ReviewService(AppDbContext db, TxRunner tx)
{
    public static readonly string[] ModerationRules =
    [
        "Hakaret, küfür veya aşağılayıcı ifade",
        "Kişisel bilgi paylaşımı (telefon, adres, kimlik vb.)",
        "Reklam, spam veya başka işletmeye yönlendirme",
        "Nefret söylemi veya ayrımcılık",
        "Siparişle / marketle ilgisiz içerik",
        "Yasa dışı içerik"
    ];

    private IQueryable<Review> Public => db.Reviews.AsNoTracking().Where(r => r.IsVisible && r.DeletedAt == null);

    public async Task<Dictionary<long, (double? Average, int Count)>> RatingsAsync(List<long> marketIds)
    {
        var rows = await Public.Where(r => marketIds.Contains(r.MarketId))
            .GroupBy(r => r.MarketId).Select(g => new { g.Key, Avg = g.Average(r => (double)r.Rating), Count = g.Count() }).ToListAsync();
        return rows.ToDictionary(x => x.Key, x => ((double?)Math.Round(x.Avg, 1), x.Count));
    }

    public async Task<ReviewSummaryDto> MarketReviewsAsync(long marketId, int page)
    {
        if (!await db.Markets.AnyAsync(m => m.Id == marketId)) throw BusinessException.NotFound("Market bulunamadı.");
        page = Math.Max(1, page);
        const int size = 10;
        var q = Public.Where(r => r.MarketId == marketId);
        var dist = await q.GroupBy(r => r.Rating).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        var total = dist.Sum(d => d.C);
        var avg = total == 0 ? (double?)null : Math.Round(dist.Sum(d => d.Key * d.C) / (double)total, 1);
        var items = await Project(q.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Skip((page - 1) * size).Take(size), withOrderNo: false);
        return new ReviewSummaryDto(avg, total, Enumerable.Range(1, 5).Select(s => dist.FirstOrDefault(d => d.Key == s)?.C ?? 0).ToArray(),
            items, total, page, size);
    }

    /// <summary>Market sahibi: yalnızca kendi marketinin yorumları (silinmişler hariç; gizlenenler işaretli).</summary>
    public async Task<ReviewSummaryDto> PanelReviewsAsync(long marketId, int page)
    {
        page = Math.Max(1, page);
        const int size = 20;
        var all = db.Reviews.AsNoTracking().Where(r => r.MarketId == marketId && r.DeletedAt == null);
        var pub = all.Where(r => r.IsVisible);
        var dist = await pub.GroupBy(r => r.Rating).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        var count = dist.Sum(d => d.C);
        var total = await all.CountAsync();
        var items = await Project(all.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Skip((page - 1) * size).Take(size), withOrderNo: true);
        return new ReviewSummaryDto(count == 0 ? null : Math.Round(dist.Sum(d => d.Key * d.C) / (double)count, 1), count,
            Enumerable.Range(1, 5).Select(s => dist.FirstOrDefault(d => d.Key == s)?.C ?? 0).ToArray(), items, total, page, size);
    }

    public async Task<Dictionary<long, ReviewDto>> ForOrdersAsync(long customerId, List<long> orderIds)
    {
        var list = await Project(db.Reviews.AsNoTracking().Where(r => r.CustomerUserId == customerId && r.DeletedAt == null && orderIds.Contains(r.OrderId)), true);
        return list.ToDictionary(r => r.OrderId);
    }

    public Task<ReviewDto> CreateAsync(long customerId, long orderId, ReviewRequest req) => tx.RunAsync(async () =>
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Market)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerUserId == customerId)
            ?? throw BusinessException.NotFound("Sipariş bulunamadı.");
        if (order.Status != OrderStatus.Delivered)
            throw BusinessException.Conflict("Yalnızca teslim edilmiş siparişler değerlendirilebilir.");
        if (order.Market!.OwnerUserId == customerId)
            throw BusinessException.Forbidden("Kendi marketinizi değerlendiremezsiniz.");

        var comment = Clean(req.Comment);
        var existing = await db.Reviews.FirstOrDefaultAsync(r => r.OrderId == orderId);
        if (existing != null && existing.DeletedAt == null)
            throw BusinessException.Conflict("Bu siparişi zaten değerlendirdiniz. Mevcut değerlendirmenizi düzenleyebilirsiniz.");

        Review review;
        if (existing != null)
        {
            // Silinmiş değerlendirme geri açılır (sipariş başına tek kayıt). Yönetici gizlemesi korunur.
            Audit(existing, ReviewAuditAction.Restored, customerId, ActorType.Customer, req.Rating, comment, null);
            existing.Rating = req.Rating; existing.Comment = comment; existing.DeletedAt = null; existing.UpdatedAt = DateTime.UtcNow;
            review = existing;
        }
        else
        {
            review = new Review { OrderId = orderId, MarketId = order.MarketId, CustomerUserId = customerId, Rating = req.Rating, Comment = comment };
            db.Reviews.Add(review);
            await db.SaveChangesAsync(); // OrderId UNIQUE: eşzamanlı ikinci istek burada 409'a düşer
            Audit(review, ReviewAuditAction.Created, customerId, ActorType.Customer, req.Rating, comment, null, includeOld: false);
        }
        await db.SaveChangesAsync();
        return await GetAsync(review.Id);
    });

    public Task<ReviewDto> UpdateAsync(long customerId, long reviewId, ReviewRequest req) => tx.RunAsync(async () =>
    {
        var r = await OwnAsync(customerId, reviewId);
        var comment = Clean(req.Comment);
        Audit(r, ReviewAuditAction.Edited, customerId, ActorType.Customer, req.Rating, comment, null);
        r.Rating = req.Rating; r.Comment = comment; r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetAsync(r.Id);
    });

    public Task DeleteAsync(long customerId, long reviewId) => tx.RunAsync(async () =>
    {
        var r = await OwnAsync(customerId, reviewId);
        Audit(r, ReviewAuditAction.Deleted, customerId, ActorType.Customer, null, null, null);
        r.DeletedAt = DateTime.UtcNow; r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    });

    // ---------- Yönetici ----------
    public async Task<List<ReviewDto>> AdminListAsync(bool? visible, long? marketId, bool includeDeleted)
    {
        var q = db.Reviews.AsNoTracking().AsQueryable();
        if (!includeDeleted) q = q.Where(r => r.DeletedAt == null);
        if (visible != null) q = q.Where(r => r.IsVisible == visible);
        if (marketId != null) q = q.Where(r => r.MarketId == marketId);
        return await Project(q.OrderByDescending(r => r.CreatedAt).Take(200), withOrderNo: true, withMarket: true, fullName: true);
    }

    public Task<ReviewDto> SetVisibilityAsync(long adminId, long reviewId, ReviewVisibilityRequest req) => tx.RunAsync(async () =>
    {
        var r = await db.Reviews.FirstOrDefaultAsync(x => x.Id == reviewId) ?? throw BusinessException.NotFound("Yorum bulunamadı.");
        if (!req.IsVisible)
        {
            if (string.IsNullOrWhiteSpace(req.Rule) || !ModerationRules.Contains(req.Rule))
                throw BusinessException.BadRequest("Gizleme için moderasyon kurallarından biri seçilmelidir.");
            var reason = string.IsNullOrWhiteSpace(req.Note) ? req.Rule : $"{req.Rule} — {req.Note.Trim()}";
            Audit(r, ReviewAuditAction.Hidden, adminId, ActorType.Admin, null, null, reason);
            r.IsVisible = false; r.HiddenReason = reason; r.HiddenByUserId = adminId; r.HiddenAt = DateTime.UtcNow;
        }
        else
        {
            Audit(r, ReviewAuditAction.Shown, adminId, ActorType.Admin, null, null, string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim());
            r.IsVisible = true; r.HiddenReason = null; r.HiddenByUserId = null; r.HiddenAt = null;
        }
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetAsync(r.Id, fullName: true);
    });

    public async Task<List<ReviewAuditDto>> HistoryAsync(long reviewId) =>
        await db.ReviewAudits.AsNoTracking().Where(a => a.ReviewId == reviewId).OrderBy(a => a.Id)
            .Select(a => new ReviewAuditDto(a.Action.ToString(), a.ActorType.ToString(), a.OldRating, a.OldComment, a.NewRating, a.NewComment, a.Note,
                DateTime.SpecifyKind(a.CreatedAt, DateTimeKind.Utc))).ToListAsync();

    // ---------- yardımcılar ----------
    private async Task<Review> OwnAsync(long customerId, long reviewId) =>
        await db.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId && r.CustomerUserId == customerId && r.DeletedAt == null)
        ?? throw BusinessException.NotFound("Değerlendirme bulunamadı.");

    private void Audit(Review r, ReviewAuditAction action, long? actor, ActorType type, int? newRating, string? newComment, string? note, bool includeOld = true) =>
        db.ReviewAudits.Add(new ReviewAudit
        {
            ReviewId = r.Id, Action = action, ActorUserId = actor, ActorType = type,
            OldRating = includeOld ? r.Rating : null, OldComment = includeOld ? r.Comment : null,
            NewRating = newRating, NewComment = newComment, Note = note
        });

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>"Ahmet Yılmaz" → "Ahmet Y." (herkese açık listelerde gizlilik)</summary>
    public static string Mask(string fullName)
    {
        var p = (fullName ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return p.Length switch { 0 => "Müşteri", 1 => p[0], _ => $"{string.Join(' ', p[..^1])} {char.ToUpper(p[^1][0])}." };
    }

    private async Task<ReviewDto> GetAsync(long id, bool fullName = false) =>
        (await Project(db.Reviews.AsNoTracking().Where(r => r.Id == id), true, true, fullName)).Single();

    private async Task<List<ReviewDto>> Project(IQueryable<Review> q, bool withOrderNo, bool withMarket = false, bool fullName = false)
    {
        var rows = await q.Join(db.Orders, r => r.OrderId, o => o.Id, (r, o) => new { r, o.OrderNumber, o.CustomerNameSnapshot })
            .Join(db.Markets, x => x.r.MarketId, m => m.Id, (x, m) => new { x.r, x.OrderNumber, x.CustomerNameSnapshot, MarketName = m.Name })
            .ToListAsync();
        // Join sırayı bozabilir: verilen sırayı Id listesine göre koru
        var order = await q.Select(r => r.Id).ToListAsync();
        var byId = rows.ToDictionary(x => x.r.Id);
        return order.Where(byId.ContainsKey).Select(id => byId[id]).Select(x => new ReviewDto(
            x.r.Id, x.r.OrderId, withOrderNo ? x.OrderNumber : null, x.r.Rating, x.r.Comment,
            fullName ? x.CustomerNameSnapshot : Mask(x.CustomerNameSnapshot),
            DateTime.SpecifyKind(x.r.CreatedAt, DateTimeKind.Utc), DateTime.SpecifyKind(x.r.UpdatedAt, DateTimeKind.Utc),
            x.r.UpdatedAt > x.r.CreatedAt.AddSeconds(5), x.r.IsVisible, x.r.HiddenReason, x.r.DeletedAt != null,
            withMarket ? x.MarketName : null)).ToList();
    }
}
