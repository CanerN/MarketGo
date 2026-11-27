using System.Net;
using System.Security.Claims;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketGo.API.Controllers;

internal static class ClientIp
{
    /// <summary>Ödeme kuruluşuna iletilecek istemci IP'si (IPv4 tercih edilir).</summary>
    public static string Of(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        if (ip == null || IPAddress.IsLoopback(ip)) return "127.0.0.1";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.ToString();
    }
}

/// <summary>/api/shop/* : müşteri vitrini (market/ürün listeleme herkese açık) ve müşteri siparişleri.</summary>
[ApiController]
[Route("api/shop")]
public class ShopController(ShopService shop, OrderService orders, PaymentService payments, ReviewService reviews) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);
    /// <summary>Herkese açık uçlarda: giriş yapmış müşteri varsa Id'si (favori işareti için).</summary>
    private long? CustomerIdOrNull => User.IsInRole(RoleNames.Customer) && long.TryParse(User.FindFirstValue("sub"), out var id) ? id : null;

    private async Task<List<OrderDto>> WithReviews(List<OrderDto> list)
    {
        var map = await reviews.ForOrdersAsync(UserId, list.Select(o => o.Id).ToList());
        foreach (var o in list) o.MyReview = map.GetValueOrDefault(o.Id);
        return list;
    }

    [HttpGet("markets")]
    public Task<List<ShopMarketDto>> Markets([FromQuery] double? lat, [FromQuery] double? lng, [FromQuery] string? search)
        => shop.MarketsAsync(lat, lng, search, CustomerIdOrNull);

    [HttpGet("markets/{id:long}")]
    public Task<ShopMarketDto> Market(long id) => shop.MarketAsync(id, CustomerIdOrNull);

    [HttpGet("markets/{id:long}/products")]
    public Task<List<ShopProductDto>> Products(long id, [FromQuery] string? search, [FromQuery] long? categoryId)
        => shop.ProductsAsync(id, search, categoryId);

    [HttpGet("categories")]
    public Task<List<Category>> Categories() => shop.CategoriesAsync();

    /// <summary>Tüm marketlerde ürün arama / kategoriye göre listeleme (salt okunur, yeni uç nokta).</summary>
    [HttpGet("products/search")]
    public Task<List<ProductSearchDto>> SearchProducts([FromQuery] string? q, [FromQuery] long? categoryId, [FromQuery] double? lat, [FromQuery] double? lng)
        => shop.SearchProductsAsync(q, categoryId, lat, lng);

    /// <summary>Online ödemenin kullanılabilirliği ve test ortamı bilgisi (sepette gösterilir).</summary>
    [HttpGet("payment-config")]
    public PaymentConfigDto PaymentConfig() => payments.Config();

    [Authorize(Roles = RoleNames.Customer), HttpPost("orders")]
    public async Task<ActionResult<OrderDto>> CreateOrder(CreateOrderRequest r) => StatusCode(201, await orders.CreateAsync(UserId, r));

    /// <summary>Ödeme bekleyen sipariş için ödeme sayfası açar (ya da açık olanı döndürür).</summary>
    [Authorize(Roles = RoleNames.Customer), HttpPost("orders/{id:long}/pay")]
    public Task<StartPaymentResponse> Pay(long id) => payments.StartAsync(UserId, id, ClientIp.Of(HttpContext));

    [Authorize(Roles = RoleNames.Customer), HttpGet("orders")]
    public async Task<List<OrderDto>> MyOrders() => await WithReviews(await orders.CustomerOrdersAsync(UserId));

    [Authorize(Roles = RoleNames.Customer), HttpGet("orders/{id:long}")]
    public async Task<OrderDto> MyOrder(long id) => (await WithReviews([await orders.CustomerOrderAsync(UserId, id)]))[0];

    [Authorize(Roles = RoleNames.Customer), HttpPost("orders/{id:long}/cancel")]
    public async Task<OrderDto> Cancel(long id, OrderActionRequest r)
    {
        await orders.CustomerCancelAsync(UserId, id, r.Reason);
        await payments.ProcessRefundsAsync(id); // iade hemen denenir; olmazsa arka planda tekrar
        return await orders.CustomerOrderAsync(UserId, id);
    }
}

/// <summary>Ödeme kuruluşu dönüşü. Müşterinin tarayıcısı iyzico ödeme sayfasından buraya POST edilir.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/payments")]
public class PaymentsController(PaymentService payments, ILogger<PaymentsController> log) : ControllerBase
{
    [HttpPost("iyzico/callback"), Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> IyzicoCallback([FromForm] string? token)
    {
        long? orderId = null;
        var result = PaymentReturn.Pending;
        try
        {
            // Gelen form verisine güvenilmez: sonuç token ile iyzico'dan sunucu tarafında sorgulanır
            (orderId, result) = await payments.CompleteByTokenAsync(token);
        }
        catch (Exception ex) { log.LogError(ex, "Ödeme dönüşü işlenemedi"); }

        var q = result switch
        {
            PaymentReturn.Success => "basarili",
            PaymentReturn.Failed => "basarisiz",
            PaymentReturn.Refunded => "iade",
            _ => "kontrol"
        };
        var url = $"{payments.PublicUrl}/siparislerim?odeme={q}" + (orderId != null ? $"&siparis={orderId}" : "");
        return new RedirectResult(url, permanent: false, preserveMethod: false); // 302 → tarayıcı GET ile açar
    }
}

/// <summary>Oturum açmış kullanıcının bildirimleri.</summary>
[ApiController]
[Authorize]
[Route("api/me/notifications")]
public class NotificationsController(NotificationService notifications) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public Task<NotificationListDto> List() => notifications.ListAsync(UserId);

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll() { await notifications.MarkAllReadAsync(UserId); return NoContent(); }
}

[ApiController]
[Authorize(Roles = RoleNames.Admin)]
[Route("api/admin")]
public class AdminController(AdminService admin, PaymentService payments) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);

    [HttpGet("markets")]
    public Task<List<AdminMarketDto>> Markets([FromQuery] MarketStatus? status) => admin.MarketsAsync(status);

    [HttpPost("markets/{id:long}/approve")]
    public async Task<IActionResult> Approve(long id) { await admin.SetMarketStatusAsync(id, MarketStatus.Approved, UserId, null); return NoContent(); }

    [HttpPost("markets/{id:long}/reject")]
    public async Task<IActionResult> Reject(long id, RejectMarketRequest r) { await admin.SetMarketStatusAsync(id, MarketStatus.Rejected, UserId, r.Reason); return NoContent(); }

    [HttpPost("markets/{id:long}/suspend")]
    public async Task<IActionResult> Suspend(long id) { await admin.SetMarketStatusAsync(id, MarketStatus.Suspended, UserId, null); return NoContent(); }

    [HttpGet("categories")]
    public Task<List<Category>> Categories() => admin.CategoriesAsync();

    [HttpPost("categories")]
    public async Task<ActionResult<Category>> CreateCategory(CategoryRequest r) => StatusCode(201, await admin.CreateCategoryAsync(r));

    [HttpPatch("categories/{id:long}/toggle")]
    public Task<Category> ToggleCategory(long id) => admin.ToggleCategoryAsync(id);

    // ---------- İadeler ----------
    [HttpGet("refunds")]
    public Task<List<RefundAdminDto>> Refunds([FromQuery] RefundStatus? status) => payments.AdminRefundsAsync(status);

    [HttpPost("refunds/{id:long}/retry")]
    public async Task<IActionResult> RetryRefund(long id) { await payments.RetryRefundAsync(id); return NoContent(); }

    [HttpPost("refunds/{id:long}/mark-manual")]
    public async Task<IActionResult> MarkManual(long id, ResolveRefundRequest r) { await payments.MarkRefundManualAsync(id, UserId, r.Note); return NoContent(); }
}
