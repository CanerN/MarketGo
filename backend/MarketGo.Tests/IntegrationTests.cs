using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MarketGo.Tests;

/// <summary>
/// Gerçek API + geliştirme veritabanı üzerinde uçtan uca testler. Yalnızca MARKETGO_IT=1 iken çalışır.
/// Kendi test kullanıcılarını ve marketlerini oluşturur, sonunda TÜM test verisini siler. E-posta gönderilmez (SMTP kapalı).
/// </summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MARKETGO_IT") != "1")
            Skip = "Entegrasyon testleri için MARKETGO_IT=1 ayarlayın (geliştirme veritabanını kullanır).";
    }
}

/// <summary>Ödeme kuruluşu yerine: iadeleri her zaman başarılı sayar ve çağrıları sayar.</summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    private int refundCalls;
    public int RefundCalls => Volatile.Read(ref refundCalls);
    public string Name => "Fake";
    public bool IsConfigured => true;
    public bool IsTestMode => true;
    public Task<CheckoutInitResult> InitializeCheckoutAsync(CheckoutInitRequest req) =>
        Task.FromResult(new CheckoutInitResult(false, null, null, "Testte ödeme sayfası yok."));
    public Task<CheckoutResult> RetrieveCheckoutAsync(string token, string conversationId) =>
        Task.FromResult(new CheckoutResult(CheckoutOutcome.Failed, null, null, null, null, null, null, null, null, "Testte ödeme yok."));
    public Task<RefundResult> RefundAsync(string providerTransactionId, decimal amount, string conversationId, string ip)
    {
        Interlocked.Increment(ref refundCalls);
        return Task.FromResult(new RefundResult(true, $"fake-refund-{providerTransactionId}", null));
    }
}

public class AppFixture : IAsyncLifetime
{
    public static bool Enabled => Environment.GetEnvironmentVariable("MARKETGO_IT") == "1";
    public const string Password = "Test1234A";
    public readonly string Tag = Guid.NewGuid().ToString("N")[..8];
    public readonly FakePaymentGateway Gateway = new();

    public WebApplicationFactory<Program> Factory = null!;
    public long Owner1Id, Owner2Id, CustAId, CustBId, Market1Id, Market2Id, ProductId, AddressAId, AddressBId;
    public HttpClient Owner1 = null!, Owner2 = null!, CustA = null!, CustB = null!, Anon = null!;

    public async Task InitializeAsync()
    {
        if (!Enabled) return;
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Smtp:Host", ""); // test sırasında e-posta gönderilmez
            b.ConfigureTestServices(s => s.AddSingleton<IPaymentGateway>(Gateway)); // gerçek ödeme kuruluşuna çağrı yapılmaz
        });

        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        async Task<User> NewUser(string name, string role, string? phone)
        {
            var u = new User { FullName = $"IT {name} Test", Email = $"it.{name}.{Tag}@example.com", UserName = $"it.{name}.{Tag}@example.com", EmailConfirmed = true, PhoneNumber = phone };
            var r = await users.CreateAsync(u, Password);
            Assert.True(r.Succeeded, string.Join(",", r.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(u, role);
            return u;
        }
        var o1 = await NewUser("owner1", RoleNames.MarketOwner, "05320000001");
        var o2 = await NewUser("owner2", RoleNames.MarketOwner, "05320000002");
        var a = await NewUser("custa", RoleNames.Customer, "05320000003");
        var b = await NewUser("custb", RoleNames.Customer, "05320000004");
        (Owner1Id, Owner2Id, CustAId, CustBId) = (o1.Id, o2.Id, a.Id, b.Id);

        Market NewMarket(long owner, string n) => new()
        {
            OwnerUserId = owner, Name = $"IT {n} {Tag}", Phone = "02160000000", City = "İstanbul", District = "Kadıköy", AddressLine = "Test Sokak 1",
            Latitude = 40.99m, Longitude = 29.03m, Status = MarketStatus.Approved, HomeDeliveryEnabled = true, DeliveryRadiusKm = 0
        };
        var m1 = NewMarket(o1.Id, "Market1");
        var m2 = NewMarket(o2.Id, "Market2");
        db.Markets.AddRange(m1, m2);
        await db.SaveChangesAsync();
        (Market1Id, Market2Id) = (m1.Id, m2.Id);

        var cat = await db.Categories.OrderBy(c => c.Id).FirstAsync();
        var pname = $"IT Ürün {Tag}";
        var p = new MarketProduct
        {
            MarketId = m1.Id, Name = pname, NormalizedName = Text.NormalizeName(pname), CategoryId = cat.Id, Unit = UnitType.Piece,
            SalePrice = 10, IsActive = true, IsAvailableForOnlineOrder = true
        };
        p.Batches.Add(new StockBatch { MarketId = m1.Id, BatchCode = StockService.DefaultBatch, OnHandQuantity = 100 });
        db.MarketProducts.Add(p);
        CustomerAddress Addr(long uid) => new()
        {
            UserId = uid, Title = "Ev", City = "İstanbul", District = "Kadıköy", Neighborhood = "Caferağa", Street = "Test Sokak",
            BuildingNo = "1", ApartmentNo = "1", IsDefault = true
        };
        var aa = Addr(a.Id); var ab = Addr(b.Id);
        db.Addresses.AddRange(aa, ab);
        await db.SaveChangesAsync();
        (ProductId, AddressAId, AddressBId) = (p.Id, aa.Id, ab.Id);

        Anon = Factory.CreateClient();
        Owner1 = await Login(o1.Email!); Owner2 = await Login(o2.Email!); CustA = await Login(a.Email!); CustB = await Login(b.Email!);
    }

    private async Task<HttpClient> Login(string email)
    {
        var c = Factory.CreateClient();
        var res = await c.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    public async Task DisposeAsync()
    {
        if (!Enabled) return;
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var mids = new[] { Market1Id, Market2Id };
        var uids = new[] { Owner1Id, Owner2Id, CustAId, CustBId };
        var orderIds = await db.Orders.Where(o => mids.Contains(o.MarketId)).Select(o => o.Id).ToListAsync();
        var reviewIds = await db.Reviews.Where(r => mids.Contains(r.MarketId)).Select(r => r.Id).ToListAsync();

        await db.ReviewAudits.Where(x => reviewIds.Contains(x.ReviewId)).ExecuteDeleteAsync();
        await db.Reviews.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.Favorites.Where(x => uids.Contains(x.UserId) || mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.Notifications.Where(x => uids.Contains(x.UserId)).ExecuteDeleteAsync();
        await db.StockMovements.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.SaleItems.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.Sales.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.StockReservations.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.OrderStatusHistory.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync();
        await db.PaymentRefunds.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync();
        await db.OrderPayments.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync();
        await db.OrderItems.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.Orders.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.StockBatches.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.MarketProducts.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.MarketWorkingHours.Where(x => mids.Contains(x.MarketId)).ExecuteDeleteAsync();
        await db.Markets.Where(x => mids.Contains(x.Id)).ExecuteDeleteAsync();
        await db.Addresses.Where(x => uids.Contains(x.UserId)).ExecuteDeleteAsync();
        await db.RefreshTokens.Where(x => uids.Contains(x.UserId)).ExecuteDeleteAsync();
        foreach (var id in uids)
            if (await users.FindByIdAsync(id.ToString()) is { } u) await users.DeleteAsync(u);
        await Factory.DisposeAsync();
    }
}

[CollectionDefinition("api", DisableParallelization = true)]
public class ApiCollection : ICollectionFixture<AppFixture>;

[Collection("api")]
public class IntegrationTests(AppFixture f)
{
    // ---------- yardımcılar ----------
    private static async Task<(HttpStatusCode Status, JsonElement Body)> Send(HttpClient c, HttpMethod m, string url, object? body = null)
    {
        using var req = new HttpRequestMessage(m, url);
        if (body != null) req.Content = JsonContent.Create(body);
        using var res = await c.SendAsync(req);
        var txt = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, string.IsNullOrWhiteSpace(txt) ? default : JsonDocument.Parse(txt).RootElement.Clone());
    }
    private static Task<(HttpStatusCode, JsonElement)> Get(HttpClient c, string u) => Send(c, HttpMethod.Get, u);
    private static Task<(HttpStatusCode, JsonElement)> Post(HttpClient c, string u, object? b = null) => Send(c, HttpMethod.Post, u, b ?? new { });
    private static Task<(HttpStatusCode, JsonElement)> Put(HttpClient c, string u, object b) => Send(c, HttpMethod.Put, u, b);
    private static Task<(HttpStatusCode, JsonElement)> Delete(HttpClient c, string u) => Send(c, HttpMethod.Delete, u);

    private static object Week(Func<int, (string? open, string? close)> f) => new
    {
        days = Enumerable.Range(0, 7).Select(d => { var (o, c) = f(d); return new { dayOfWeek = d, isClosed = o == null, openTime = o, closeTime = c }; }).ToArray()
    };

    private async Task ResetMarket1()
    {
        using var scope = f.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.MarketWorkingHours.Where(h => h.MarketId == f.Market1Id).ExecuteDeleteAsync();
        await db.Markets.Where(m => m.Id == f.Market1Id).ExecuteUpdateAsync(s => s
            .SetProperty(m => m.IsAcceptingOrders, true).SetProperty(m => m.IsTemporarilyClosed, false).SetProperty(m => m.TemporarilyClosedUntil, (DateTime?)null));
    }

    private Task<(HttpStatusCode, JsonElement)> Order(HttpClient c, long addressId, int qty = 1) => Post(c, "/api/shop/orders", new
    {
        marketId = f.Market1Id, items = new[] { new { marketProductId = f.ProductId, quantity = qty } }, orderType = "HomeDelivery",
        paymentOption = "CashOnDelivery", deliveryAddressId = addressId, clientRequestId = Guid.NewGuid().ToString()
    });

    private async Task<long> DeliveredOrder(int qty = 1)
    {
        var (s, o) = await Order(f.CustA, f.AddressAId, qty);
        Assert.Equal(HttpStatusCode.Created, s);
        var id = o.GetProperty("id").GetInt64();
        foreach (var step in new[] { "approve", "preparing", "ready", "out-for-delivery" })
            Assert.Equal(HttpStatusCode.OK, (await Post(f.Owner1, $"/api/panel/orders/{id}/{step}")).Item1);
        var (ds, _) = await Post(f.Owner1, $"/api/panel/orders/{id}/deliver", new { paymentReceived = true, paymentMethod = "Cash" });
        Assert.Equal(HttpStatusCode.OK, ds);
        return id;
    }

    private async Task<JsonElement> ShopMarket(HttpClient c, long id) => (await Get(c, $"/api/shop/markets/{id}")).Item2;

    // ===================== 1) ÇALIŞMA SAATLERİ =====================

    [IntegrationFact]
    public async Task T1_Calisma_saatleri_kaydedilir_ve_dogrulanir()
    {
        await ResetMarket1();
        var (bad, _) = await Put(f.Owner1, "/api/panel/working-hours", new { days = new[] { new { dayOfWeek = 1, isClosed = false, openTime = (string?)null, closeTime = (string?)null } } });
        Assert.Equal(HttpStatusCode.BadRequest, bad); // 7 gün değil

        var (missing, _) = await Put(f.Owner1, "/api/panel/working-hours", Week(d => d == 1 ? ("08:00", null) : ("08:00", "23:00")));
        Assert.Equal(HttpStatusCode.BadRequest, missing); // kapanış saati yok

        var (ok, body) = await Put(f.Owner1, "/api/panel/working-hours",
            Week(d => d switch { 0 => (null, null), 5 => ("18:00", "02:00"), 6 => ("09:00", "00:00"), _ => ("08:00", "23:00") }));
        Assert.Equal(HttpStatusCode.OK, ok);
        Assert.True(body.GetProperty("hasSchedule").GetBoolean());
        var days = body.GetProperty("days");
        Assert.Equal("08:00", days[1].GetProperty("openTime").GetString());
        Assert.True(days[5].GetProperty("overnight").GetBoolean());   // Cuma 18:00–02:00
        Assert.True(days[0].GetProperty("isClosed").GetBoolean());    // Pazar

        // Tekrar kaydetmek mükerrer gün oluşturmaz
        await Put(f.Owner1, "/api/panel/working-hours", Week(_ => ("08:00", "23:00")));
        using var scope = f.Factory.Services.CreateScope();
        Assert.Equal(7, await scope.ServiceProvider.GetRequiredService<AppDbContext>().MarketWorkingHours.CountAsync(h => h.MarketId == f.Market1Id));

        var (ps, pub) = await Get(f.Anon, $"/api/shop/markets/{f.Market1Id}/working-hours");
        Assert.Equal(HttpStatusCode.OK, ps);
        Assert.Equal(7, pub.GetProperty("days").GetArrayLength());
    }

    [IntegrationFact]
    public async Task T2_Kapali_markete_siparis_verilemez()
    {
        await ResetMarket1();
        await Put(f.Owner1, "/api/panel/working-hours", Week(_ => (null, null)));
        var m = await ShopMarket(f.CustA, f.Market1Id);
        Assert.Equal("Closed", m.GetProperty("openStatus").GetProperty("state").GetString());
        Assert.False(m.GetProperty("openStatus").GetProperty("canOrder").GetBoolean());
        var (s, b) = await Order(f.CustA, f.AddressAId);
        Assert.Equal(HttpStatusCode.Conflict, s);
        Assert.Contains("kapalı", b.GetProperty("title").GetString());

        // Ürünler kapalıyken de görüntülenebilir
        Assert.Equal(HttpStatusCode.OK, (await Get(f.Anon, $"/api/shop/markets/{f.Market1Id}/products")).Item1);

        await Put(f.Owner1, "/api/panel/working-hours", Week(_ => ("00:00", "00:00"))); // 24 saat açık
        Assert.Equal("Open", (await ShopMarket(f.CustA, f.Market1Id)).GetProperty("openStatus").GetProperty("state").GetString());
        var (s2, o) = await Order(f.CustA, f.AddressAId);
        Assert.Equal(HttpStatusCode.Created, s2);
        await Post(f.CustA, $"/api/shop/orders/{o.GetProperty("id").GetInt64()}/cancel", new { reason = "test" });
    }

    [IntegrationFact]
    public async Task T3_Gecici_kapanis_ve_siparis_alimini_durdurma()
    {
        await ResetMarket1();
        await Put(f.Owner1, "/api/panel/working-hours", Week(_ => ("00:00", "00:00")));

        var (_, existing) = await Order(f.CustA, f.AddressAId); // kapanıştan ÖNCE verilmiş sipariş
        var existingId = existing.GetProperty("id").GetInt64();

        var (tc, tb) = await Post(f.Owner1, "/api/panel/market/temporary-close", new { mode = "indefinite" });
        Assert.Equal(HttpStatusCode.OK, tc);
        Assert.True(tb.GetProperty("isTemporarilyClosed").GetBoolean());
        Assert.Equal("TemporarilyClosed", (await ShopMarket(f.CustA, f.Market1Id)).GetProperty("openStatus").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Order(f.CustA, f.AddressAId)).Item1);

        // Geçici kapanış mevcut siparişin yönetimini engellemez
        Assert.Equal(HttpStatusCode.OK, (await Post(f.Owner1, $"/api/panel/orders/{existingId}/approve")).Item1);

        await Post(f.Owner1, "/api/panel/market/temporary-close", new { mode = "open" });
        Assert.Equal("Open", (await ShopMarket(f.CustA, f.Market1Id)).GetProperty("openStatus").GetProperty("state").GetString());

        // Sipariş alımını durdurma
        using (var req = new HttpRequestMessage(HttpMethod.Patch, "/api/panel/market/accepting-orders") { Content = JsonContent.Create(false) })
            Assert.Equal(HttpStatusCode.NoContent, (await f.Owner1.SendAsync(req)).StatusCode);
        Assert.Equal("NotAcceptingOrders", (await ShopMarket(f.CustA, f.Market1Id)).GetProperty("openStatus").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Order(f.CustA, f.AddressAId)).Item1);
        Assert.Equal(HttpStatusCode.OK, (await Post(f.Owner1, $"/api/panel/orders/{existingId}/preparing")).Item1); // yönetim sürer
        Assert.Equal(HttpStatusCode.OK, (await Post(f.Owner1, $"/api/panel/orders/{existingId}/cancel", new { reason = "test" })).Item1);

        // "Bir sonraki açılışa kadar" → bitiş zamanı gelecekte
        await ResetMarket1();
        await Put(f.Owner1, "/api/panel/working-hours", Week(_ => ("08:00", "23:00")));
        var (uc, ub) = await Post(f.Owner1, "/api/panel/market/temporary-close", new { mode = "untilNextOpening" });
        Assert.Equal(HttpStatusCode.OK, uc);
        Assert.True(ub.GetProperty("temporarilyClosedUntil").GetDateTime() > DateTime.UtcNow);
        await ResetMarket1();
    }

    // ===================== 2) FAVORİLER =====================

    [IntegrationFact]
    public async Task T4_Favoriler_ekle_cikar_tekrar_yok_yetki()
    {
        await ResetMarket1();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(f.Anon, "/api/shop/favorites", new { marketId = f.Market1Id })).Item1);

        Assert.Equal(HttpStatusCode.NoContent, (await Post(f.CustA, "/api/shop/favorites", new { marketId = f.Market1Id })).Item1);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(f.CustA, "/api/shop/favorites", new { marketId = f.Market1Id })).Item1); // ikinci kez
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Post(f.CustA, "/api/shop/favorites", new { marketId = f.Market1Id }))); // eşzamanlı
        using (var scope = f.Factory.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Favorites.CountAsync(x => x.UserId == f.CustAId && x.MarketId == f.Market1Id));

        Assert.True((await ShopMarket(f.CustA, f.Market1Id)).GetProperty("isFavorite").GetBoolean());
        Assert.False((await ShopMarket(f.CustB, f.Market1Id)).GetProperty("isFavorite").GetBoolean());

        // B, A'nın favorisini silemez (uç nokta yalnızca kendi kayıtlarına uygulanır)
        await Delete(f.CustB, $"/api/shop/favorites/{f.Market1Id}");
        var (_, listA) = await Get(f.CustA, "/api/shop/favorites");
        Assert.Contains(listA.EnumerateArray(), x => x.GetProperty("marketId").GetInt64() == f.Market1Id);

        // Askıya alınan market favoride kalır, sipariş verilemez olarak işaretlenir
        await Post(f.CustA, "/api/shop/favorites", new { marketId = f.Market2Id });
        using (var scope = f.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Markets.Where(m => m.Id == f.Market2Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MarketStatus.Suspended));
        var (_, list2) = await Get(f.CustA, "/api/shop/favorites");
        var m2 = list2.EnumerateArray().Single(x => x.GetProperty("marketId").GetInt64() == f.Market2Id);
        Assert.Equal("Unavailable", m2.GetProperty("status").GetProperty("state").GetString());
        Assert.False(m2.GetProperty("canOrder").GetBoolean());
        using (var scope = f.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Markets.Where(m => m.Id == f.Market2Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MarketStatus.Approved));

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(f.CustA, $"/api/shop/favorites/{f.Market1Id}")).Item1);
        var (_, list3) = await Get(f.CustA, "/api/shop/favorites");
        Assert.DoesNotContain(list3.EnumerateArray(), x => x.GetProperty("marketId").GetInt64() == f.Market1Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(f.Owner1, "/api/shop/favorites")).Item1); // yalnızca müşteri
    }

    // ===================== 3) YORUM VE PUANLAMA =====================

    [IntegrationFact]
    public async Task T5_Yorum_kurallari_ortalama_ve_yetki()
    {
        await ResetMarket1();

        // Tamamlanmamış sipariş değerlendirilemez
        var (_, pending) = await Order(f.CustA, f.AddressAId);
        var pendingId = pending.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.Conflict, (await Post(f.CustA, $"/api/shop/orders/{pendingId}/review", new { rating = 5 })).Item1);
        // İptal edilmiş sipariş değerlendirilemez
        await Post(f.CustA, $"/api/shop/orders/{pendingId}/cancel", new { reason = "test" });
        Assert.Equal(HttpStatusCode.Conflict, (await Post(f.CustA, $"/api/shop/orders/{pendingId}/review", new { rating = 5 })).Item1);

        var o3 = await DeliveredOrder();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(f.CustA, $"/api/shop/orders/{o3}/review", new { rating = 6 })).Item1);   // 1–5
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(f.CustA, $"/api/shop/orders/{o3}/review", new { rating = 4, comment = new string('x', 501) })).Item1);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(f.CustB, $"/api/shop/orders/{o3}/review", new { rating = 1 })).Item1);   // başkasının siparişi
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(f.Owner1, $"/api/shop/orders/{o3}/review", new { rating = 5 })).Item1); // market sahibi

        var (cs, r3) = await Post(f.CustA, $"/api/shop/orders/{o3}/review", new { rating = 4, comment = "Hızlı geldi" });
        Assert.Equal(HttpStatusCode.Created, cs);
        var r3Id = r3.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.Conflict, (await Post(f.CustA, $"/api/shop/orders/{o3}/review", new { rating = 1 })).Item1); // ikinci yorum

        // Yalnızca sahibi düzenler/siler
        Assert.Equal(HttpStatusCode.NotFound, (await Put(f.CustB, $"/api/shop/reviews/{r3Id}", new { rating = 1 })).Item1);
        Assert.Equal(HttpStatusCode.NotFound, (await Delete(f.CustB, $"/api/shop/reviews/{r3Id}")).Item1);
        Assert.Equal(HttpStatusCode.OK, (await Put(f.CustA, $"/api/shop/reviews/{r3Id}", new { rating = 5, comment = "Çok hızlı geldi" })).Item1);

        var o4 = await DeliveredOrder();
        var (_, r4) = await Post(f.CustA, $"/api/shop/orders/{o4}/review", new { rating = 2 });
        var r4Id = r4.GetProperty("id").GetInt64();

        // Ortalama: (5 + 2) / 2 = 3,5
        var (_, sum) = await Get(f.Anon, $"/api/shop/markets/{f.Market1Id}/reviews");
        Assert.Equal(3.5, sum.GetProperty("average").GetDouble());
        Assert.Equal(2, sum.GetProperty("count").GetInt32());
        var dist = sum.GetProperty("distribution");
        Assert.Equal(1, dist[1].GetInt32()); // 2 yıldız
        Assert.Equal(1, dist[4].GetInt32()); // 5 yıldız
        Assert.Equal(r4Id, sum.GetProperty("items")[0].GetProperty("id").GetInt64()); // en yeni önce
        Assert.EndsWith(".", sum.GetProperty("items")[0].GetProperty("customerName").GetString()); // "IT custa T." maskeli
        Assert.Equal(3.5, (await ShopMarket(f.Anon, f.Market1Id)).GetProperty("averageRating").GetDouble());

        // Yönetici gizlerse ortalamadan çıkar; geri gösterince döner
        using (var scope = f.Factory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<ReviewService>();
            await Assert.ThrowsAsync<BusinessException>(() => svc.SetVisibilityAsync(f.Owner1Id, r4Id, new ReviewVisibilityRequest { IsVisible = false, Rule = "keyfi" }));
            await svc.SetVisibilityAsync(f.Owner1Id, r4Id, new ReviewVisibilityRequest { IsVisible = false, Rule = ReviewService.ModerationRules[0] });
        }
        (_, sum) = await Get(f.Anon, $"/api/shop/markets/{f.Market1Id}/reviews");
        Assert.Equal(5.0, sum.GetProperty("average").GetDouble());
        Assert.Equal(1, sum.GetProperty("count").GetInt32());
        using (var scope = f.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ReviewService>().SetVisibilityAsync(f.Owner1Id, r4Id, new ReviewVisibilityRequest { IsVisible = true });

        // Müşteri silerse (kayıt korunur) ortalamadan çıkar; aynı sipariş için yeniden yazılabilir
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(f.CustA, $"/api/shop/reviews/{r4Id}")).Item1);
        Assert.Equal(1, (await Get(f.Anon, $"/api/shop/markets/{f.Market1Id}/reviews")).Item2.GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.Created, (await Post(f.CustA, $"/api/shop/orders/{o4}/review", new { rating = 3 })).Item1);
        using (var scope = f.Factory.Services.CreateScope())
        {
            var hist = await scope.ServiceProvider.GetRequiredService<ReviewService>().HistoryAsync(r4Id);
            Assert.Equal(new[] { "Created", "Hidden", "Shown", "Deleted", "Restored" }, hist.Select(h => h.Action).ToArray());
        }

        // Siparişlerim'de kendi değerlendirmesi görünür
        var (_, mine) = await Get(f.CustA, $"/api/shop/orders/{o3}");
        Assert.Equal(5, mine.GetProperty("myReview").GetProperty("rating").GetInt32());

        // Market sahibi yalnızca kendi marketinin yorumlarını görür; yönetici uçlarına erişemez
        var (_, p1) = await Get(f.Owner1, "/api/panel/reviews");
        Assert.Equal(2, p1.GetProperty("total").GetInt32());
        var (_, p2) = await Get(f.Owner2, "/api/panel/reviews");
        Assert.Equal(0, p2.GetProperty("total").GetInt32());
        Assert.Equal(0, p2.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(f.Owner1, "/api/admin/reviews")).Item1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(f.CustA, "/api/admin/reviews")).Item1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(f.CustA, "/api/panel/reviews")).Item1);
        // Market sahibinin yorum silme/düzenleme yetkisi yok
        Assert.Equal(HttpStatusCode.Forbidden, (await Delete(f.Owner1, $"/api/shop/reviews/{r3Id}")).Item1);

        // Mevcut sistem: teslim edilen siparişler stoktan düştü (2 adet), satış kaydı oluştu
        using (var scope = f.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var batch = await db.StockBatches.SingleAsync(b => b.MarketProductId == f.ProductId);
            Assert.Equal(98, batch.OnHandQuantity);
            Assert.Equal(0, batch.ReservedQuantity);
            Assert.Equal(2, await db.Sales.CountAsync(s => s.MarketId == f.Market1Id));
        }
    }

    // ===================== 6) ANINDA İADE =====================

    /// <summary>
    /// Regresyon: online ödenmiş sipariş iptal edilince iade aynı istekte tamamlanmalı. Önceden iptal isteğinin DbContext'inde
    /// izlenen bayat (Pending) iade kaydı yüzünden sonuç kaydedilmiyor, iade 'Processing' durumunda takılı kalıyordu.
    /// </summary>
    [IntegrationFact]
    public async Task T6_Odenmis_siparis_iptalinde_iade_hemen_tamamlanir()
    {
        await ResetMarket1();
        var (s, o) = await Order(f.CustA, f.AddressAId);
        Assert.Equal(HttpStatusCode.Created, s);
        var orderId = o.GetProperty("id").GetInt64();

        // Siparişi online ödenmiş hâle getir (ödeme sayfası testte olmadığı için doğrudan veritabanında)
        using (var scope = f.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.SingleAsync(x => x.Id == orderId);
            var pay = new OrderPayment
            {
                OrderId = orderId, MarketId = order.MarketId, Provider = PaymentProvider.Iyzico, Method = PaymentMethod.Online,
                Status = PaymentAttemptStatus.Succeeded, Amount = order.TotalAmount, IsTest = true, ConversationId = Guid.NewGuid().ToString("N"),
                ProviderPaymentId = $"pay-{f.Tag}", ProviderTransactionId = $"tx-{f.Tag}", CompletedAt = DateTime.UtcNow
            };
            db.OrderPayments.Add(pay);
            await db.SaveChangesAsync();
            order.PaymentOption = PaymentOption.Online;
            order.PaymentStatus = PaymentStatus.Paid;
            order.PaidPaymentId = pay.Id;
            order.PaidAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var callsBefore = f.Gateway.RefundCalls;
        var (cs, _) = await Post(f.CustA, $"/api/shop/orders/{orderId}/cancel", new { reason = "test" });
        Assert.Equal(HttpStatusCode.OK, cs);

        // Arka plan servisi de aynı iadeyi alabileceği için kısa süre beklenir; hata varken iade hiç tamamlanmıyordu.
        RefundStatus status = RefundStatus.Pending;
        for (var i = 0; i < 25; i++)
        {
            using var scope = f.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            status = await db.PaymentRefunds.Where(r => r.OrderId == orderId).Select(r => r.Status).SingleAsync();
            if (status == RefundStatus.Succeeded) break;
            await Task.Delay(200);
        }
        Assert.Equal(RefundStatus.Succeeded, status);
        Assert.Equal(callsBefore + 1, f.Gateway.RefundCalls); // ödeme kuruluşuna tek iade çağrısı

        using (var scope = f.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.SingleAsync(x => x.Id == orderId);
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.Equal(PaymentStatus.Refunded, order.PaymentStatus);
            Assert.Equal(PaymentAttemptStatus.Refunded, (await db.OrderPayments.SingleAsync(x => x.Id == order.PaidPaymentId)).Status);
        }
    }
}
