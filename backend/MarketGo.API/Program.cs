using System.Text;
using System.Text.Json.Serialization;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// ---------- Veritabanı ----------
var connectionString = cfg.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection bulunamadı. 'dotnet user-secrets' ile tanımlayın.");
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 42))));

// ---------- Identity (cookie şeması YOK, yalnızca kullanıcı/rol yönetimi) ----------
builder.Services.AddIdentityCore<User>(o =>
{
    o.Password.RequiredLength = 8;
    o.Password.RequireDigit = true;
    o.Password.RequireLowercase = false;
    o.Password.RequireUppercase = true;
    o.Password.RequireNonAlphanumeric = false;
    o.User.RequireUniqueEmail = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
})
.AddRoles<Role>()
.AddErrorDescriber<TurkishIdentityErrorDescriber>()
.AddEntityFrameworkStores<AppDbContext>();

// ---------- JWT ----------
builder.Services.Configure<JwtOptions>(cfg.GetSection("Jwt"));
var jwt = cfg.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException("Jwt:Key tanımlı değil veya 32 karakterden kısa. 'dotnet user-secrets set \"Jwt:Key\" \"<uzun-rastgele-değer>\"'");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // "sub", "role" claim adları olduğu gibi kalsın
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = jwt.Issuer,
            ValidateAudience = true, ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization();

// ---------- CORS (Vite proxy kullanılsa da tanımlı kalsın) ----------
var origin = cfg["Cors:Origin"] ?? "http://localhost:5173";
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origin).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// ---------- Rate limiting (giriş/kayıt) ----------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddFixedWindowLimiter("auth", l => { l.PermitLimit = 20; l.Window = TimeSpan.FromMinutes(1); l.QueueLimit = 0; });
    // Nominatim en fazla ~1 istek/sn ister: tüm uygulama için ortak sınır
    o.AddFixedWindowLimiter("geo", l => { l.PermitLimit = 30; l.Window = TimeSpan.FromMinutes(1); l.QueueLimit = 0; });
});

// ---------- Servisler ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.Configure<SmtpOptions>(cfg.GetSection("Smtp"));
builder.Services.AddScoped<EmailVerificationService>();
builder.Services.AddScoped<TxRunner>();
builder.Services.AddScoped<MarketContext>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<ShopService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<CariService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.Configure<IyzicoOptions>(cfg.GetSection("Iyzico"));
builder.Services.Configure<AppUrlOptions>(o => o.PublicUrl = cfg["App:PublicUrl"] ?? cfg["Cors:Origin"] ?? "http://localhost:5173");
builder.Services.AddSingleton<IPaymentGateway, IyzicoGateway>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<AddressService>();
builder.Services.AddScoped<MarketHoursService>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<FavoriteService>();
builder.Services.AddScoped<MarketImageService>();
builder.Services.AddScoped<GeoService>();
builder.Services.AddHttpClient(GeoService.ClientName, c =>
{
    c.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MarketGo/1.0 (local development)"); // Nominatim kullanım kuralı
});
builder.Services.AddHostedService<OrderMaintenanceService>();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<MarketGoOpenApiTransformer>());

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                   // /openapi/v1.json
    // Etkileşimli API dokümantasyonu: /scalar (yalnızca geliştirme). Tanıtım/AI/telemetri özellikleri kapalı.
    app.MapScalarApiReference(o => o
        .WithTitle("MarketGo API")
        .AddPreferredSecuritySchemes(MarketGoOpenApiTransformer.SchemeName)
        .EnablePersistentAuthentication()
        .HideDeveloperTools()
        .WithDotNetFlag(false)
        .DisableAgent()
        .DisableMcp()
        .DisableTelemetry());

    // Geliştirmede: migration'ları uygula + başlangıç verisi
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(scope.ServiceProvider, cfg, app.Logger);
}
else
{
    app.UseHttpsRedirection();
}

// Ürün ve market görselleri: wwwroot/uploads/{products,markets} → /uploads/...
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads", "products"));
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads", "markets"));
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads")),
    RequestPath = "/uploads",
    OnPrepareResponse = c => c.Context.Response.Headers["X-Content-Type-Options"] = "nosniff"
});

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", async (AppDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ok", database = "connected" })
                                        : Results.Problem("Veritabanına bağlanılamadı.", statusCode: 503));
app.MapControllers();

app.Run();

/// <summary>Entegrasyon testleri (WebApplicationFactory) için erişilebilir.</summary>
public partial class Program { }
