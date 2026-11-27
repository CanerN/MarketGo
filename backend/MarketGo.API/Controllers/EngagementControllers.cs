using System.Security.Claims;
using MarketGo.API.Common;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketGo.API.Controllers;

/// <summary>Vitrin: çalışma saatleri ve yorumlar herkese açık; favoriler ve değerlendirme müşteri hesabına bağlı.</summary>
[ApiController]
[Route("api/shop")]
public class ShopEngagementController(MarketHoursService hours, ReviewService reviews, FavoriteService favorites) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);

    [HttpGet("markets/{marketId:long}/working-hours")]
    public Task<WorkingHoursDto> WorkingHours(long marketId) => hours.GetAsync(marketId);

    [HttpGet("markets/{marketId:long}/reviews")]
    public Task<ReviewSummaryDto> Reviews(long marketId, [FromQuery] int page = 1) => reviews.MarketReviewsAsync(marketId, page);

    // ---------- Favoriler ----------
    [Authorize(Roles = RoleNames.Customer), HttpGet("favorites")]
    public Task<List<FavoriteDto>> Favorites([FromQuery] double? lat, [FromQuery] double? lng) => favorites.ListAsync(UserId, lat, lng);

    [Authorize(Roles = RoleNames.Customer), HttpPost("favorites")]
    public async Task<IActionResult> AddFavorite(AddFavoriteRequest r) { await favorites.AddAsync(UserId, r.MarketId); return NoContent(); }

    [Authorize(Roles = RoleNames.Customer), HttpDelete("favorites/{marketId:long}")]
    public async Task<IActionResult> RemoveFavorite(long marketId) { await favorites.RemoveAsync(UserId, marketId); return NoContent(); }

    // ---------- Değerlendirme ----------
    [Authorize(Roles = RoleNames.Customer), HttpPost("orders/{orderId:long}/review")]
    public async Task<ActionResult<ReviewDto>> CreateReview(long orderId, ReviewRequest r) => StatusCode(201, await reviews.CreateAsync(UserId, orderId, r));

    [Authorize(Roles = RoleNames.Customer), HttpPut("reviews/{reviewId:long}")]
    public Task<ReviewDto> UpdateReview(long reviewId, ReviewRequest r) => reviews.UpdateAsync(UserId, reviewId, r);

    [Authorize(Roles = RoleNames.Customer), HttpDelete("reviews/{reviewId:long}")]
    public async Task<IActionResult> DeleteReview(long reviewId) { await reviews.DeleteAsync(UserId, reviewId); return NoContent(); }
}

/// <summary>Market paneli: çalışma saatleri, geçici kapanış, market görseli, yorumlar. Market token'daki kullanıcıdan çözülür.</summary>
[ApiController]
[Authorize(Roles = RoleNames.MarketOwner)]
[Route("api/panel")]
public class PanelEngagementController(MarketContext ctx, MarketHoursService hours, ReviewService reviews, MarketImageService images) : ControllerBase
{
    [HttpGet("working-hours")]
    public async Task<WorkingHoursDto> GetHours() => await hours.GetAsync(await ctx.MarketIdAsync());

    [HttpPut("working-hours")]
    public async Task<WorkingHoursDto> SaveHours(WorkingHoursRequest r) => await hours.SaveAsync(await ctx.MarketIdAsync(), r);

    [HttpPost("market/temporary-close")]
    public async Task<WorkingHoursDto> TemporaryClose(TemporaryCloseRequest r) => await hours.SetTemporaryCloseAsync(await ctx.MarketIdAsync(), r.Mode);

    [HttpPost("market/image"), RequestSizeLimit(CatalogService.MaxImageBytes + 64 * 1024)]
    public async Task<object> UploadImage(IFormFile file) => new { imageUrl = await images.SetAsync(await ctx.MarketIdAsync(), file) };

    [HttpDelete("market/image")]
    public async Task<IActionResult> RemoveImage() { await images.SetAsync(await ctx.MarketIdAsync(), null); return NoContent(); }

    /// <summary>Yalnızca bu marketin yorumları (salt okunur: market sahibi silemez, puan değiştiremez).</summary>
    [HttpGet("reviews")]
    public async Task<ReviewSummaryDto> Reviews([FromQuery] int page = 1) => await reviews.PanelReviewsAsync(await ctx.MarketIdAsync(), page);
}

/// <summary>Yönetici yorum moderasyonu: gizle/göster (silme yok), denetim geçmişi.</summary>
[ApiController]
[Authorize(Roles = RoleNames.Admin)]
[Route("api/admin/reviews")]
public class AdminReviewsController(ReviewService reviews) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public Task<List<ReviewDto>> List([FromQuery] bool? visible, [FromQuery] long? marketId, [FromQuery] bool includeDeleted = false)
        => reviews.AdminListAsync(visible, marketId, includeDeleted);

    [HttpGet("moderation-rules")]
    public string[] Rules() => ReviewService.ModerationRules;

    [HttpPatch("{reviewId:long}/visibility")]
    public Task<ReviewDto> Visibility(long reviewId, ReviewVisibilityRequest r) => reviews.SetVisibilityAsync(UserId, reviewId, r);

    [HttpGet("{reviewId:long}/history")]
    public Task<List<ReviewAuditDto>> History(long reviewId) => reviews.HistoryAsync(reviewId);
}
