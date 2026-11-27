using MarketGo.API.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Data;

public class AppDbContext : IdentityDbContext<User, Role, long>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Market> Markets => Set<Market>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<MarketProduct> MarketProducts => Set<MarketProduct>();
    public DbSet<StockBatch> StockBatches => Set<StockBatch>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<OrderPayment> OrderPayments => Set<OrderPayment>();
    public DbSet<PaymentRefund> PaymentRefunds => Set<PaymentRefund>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<CustomerAddress> Addresses => Set<CustomerAddress>();
    public DbSet<MarketWorkingHour> MarketWorkingHours => Set<MarketWorkingHour>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ReviewAudit> ReviewAudits => Set<ReviewAudit>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<CariAccount> CariAccounts => Set<CariAccount>();
    public DbSet<CariMovement> CariMovements => Set<CariMovement>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Identity tablo adları
        b.Entity<User>().ToTable("Users");
        b.Entity<Role>().ToTable("Roles");
        b.Entity<IdentityUserRole<long>>().ToTable("UserRoles");
        b.Entity<IdentityUserClaim<long>>().ToTable("UserClaims");
        b.Entity<IdentityUserLogin<long>>().ToTable("UserLogins");
        b.Entity<IdentityRoleClaim<long>>().ToTable("RoleClaims");
        b.Entity<IdentityUserToken<long>>().ToTable("UserTokens");
        b.Entity<User>().Property(x => x.FullName).HasMaxLength(150);

        b.Entity<RefreshToken>(e =>
        {
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.RevokedReason).HasMaxLength(30);
            e.Property(x => x.CreatedByIp).HasMaxLength(45);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.RevokedAt });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Market>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.District).HasMaxLength(80);
            e.Property(x => x.AddressLine).HasMaxLength(300);
            e.Property(x => x.DeliveryFee).HasPrecision(18, 2);
            e.Property(x => x.MinDeliveryOrderAmount).HasPrecision(18, 2);
            e.Property(x => x.DeliveryRadiusKm).HasPrecision(6, 2).HasDefaultValue(5m);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.RejectionReason).HasMaxLength(500);
            e.Property(x => x.Latitude).HasPrecision(9, 6);
            e.Property(x => x.Longitude).HasPrecision(9, 6);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.OwnerUserId).IsUnique(); // MVP: bir sahip = bir market
            e.HasIndex(x => x.Status);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Markets_Lat", "Latitude BETWEEN -90 AND 90");
                t.HasCheckConstraint("CK_Markets_Lng", "Longitude BETWEEN -180 AND 180");
                t.HasCheckConstraint("CK_Markets_Timeout", "PendingOrderTimeoutMinutes BETWEEN 5 AND 1440");
            });
        });

        b.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<MarketProduct>(e =>
        {
            e.Property(x => x.Barcode).HasMaxLength(14);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.NormalizedName).HasMaxLength(200);
            e.Property(x => x.BrandName).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.SalePrice).HasPrecision(18, 2);
            e.Property(x => x.PurchasePrice).HasPrecision(18, 2);
            e.Property(x => x.CriticalStockLevel).HasPrecision(18, 3);
            e.HasAlternateKey(x => new { x.Id, x.MarketId });          // bileşik FK hedefi
            // Aynı market içinde barkod tekil. MySQL UNIQUE indekste birden çok NULL'a izin verir → barkodsuz ürünler serbest.
            e.HasIndex(x => new { x.MarketId, x.Barcode }).IsUnique();
            e.HasIndex(x => new { x.MarketId, x.NormalizedName });
            e.HasIndex(x => new { x.MarketId, x.CategoryId });
            e.HasIndex(x => new { x.MarketId, x.IsActive, x.IsAvailableForOnlineOrder });
            e.HasOne<Market>().WithMany().HasForeignKey(x => x.MarketId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_MarketProducts_Sale", "SalePrice > 0");
                t.HasCheckConstraint("CK_MarketProducts_Purchase", "PurchasePrice IS NULL OR PurchasePrice >= 0");
                t.HasCheckConstraint("CK_MarketProducts_Barcode", "Barcode IS NULL OR Barcode REGEXP '^[0-9]{8,14}$'");
                t.HasCheckConstraint("CK_MarketProducts_Critical", "CriticalStockLevel >= 0");
            });
        });

        b.Entity<StockBatch>(e =>
        {
            e.Property(x => x.BatchCode).HasMaxLength(50);
            e.Property(x => x.OnHandQuantity).HasPrecision(18, 3);
            e.Property(x => x.ReservedQuantity).HasPrecision(18, 3);
            e.HasAlternateKey(x => new { x.Id, x.MarketProductId, x.MarketId });
            e.HasIndex(x => new { x.MarketProductId, x.BatchCode }).IsUnique();
            e.HasIndex(x => new { x.MarketProductId, x.ExpiryDate });
            e.HasIndex(x => new { x.MarketId, x.ExpiryDate });
            // Bileşik FK: parti, ürünle AYNI markete ait olmak zorunda
            e.HasOne(x => x.MarketProduct).WithMany(m => m.Batches)
                .HasForeignKey(x => new { x.MarketProductId, x.MarketId })
                .HasPrincipalKey(m => new { m.Id, m.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_StockBatches_OnHand", "OnHandQuantity >= 0");
                t.HasCheckConstraint("CK_StockBatches_Reserved", "ReservedQuantity >= 0");
                t.HasCheckConstraint("CK_StockBatches_ResLeOnHand", "ReservedQuantity <= OnHandQuantity");
            });
        });

        b.Entity<Order>(e =>
        {
            e.Property(x => x.OrderNumber).HasMaxLength(32);
            e.Property(x => x.ClientRequestId).HasMaxLength(36);
            e.Property(x => x.OrderType).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PaymentOption).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.PaymentStatus).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.DeliveryAddressLine).HasMaxLength(700);
            e.Property(x => x.DeliveryAddressTitle).HasMaxLength(30);
            e.Property(x => x.DeliveryLatitude).HasPrecision(9, 6);
            e.Property(x => x.DeliveryLongitude).HasPrecision(9, 6);
            e.Property(x => x.DeliveryDistrict).HasMaxLength(80);
            e.Property(x => x.DeliveryCity).HasMaxLength(80);
            e.Property(x => x.DeliveryPhone).HasMaxLength(20);
            e.Property(x => x.CourierName).HasMaxLength(100);
            e.Property(x => x.CancelledBy).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.SubTotal).HasPrecision(18, 2);
            e.Property(x => x.DeliveryFee).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.CustomerNameSnapshot).HasMaxLength(150);
            e.Property(x => x.CustomerPhoneSnapshot).HasMaxLength(20);
            e.Property(x => x.CustomerNote).HasMaxLength(500);
            e.Property(x => x.RejectionReason).HasMaxLength(500);
            e.Property(x => x.CancellationReason).HasMaxLength(500);
            e.HasAlternateKey(x => new { x.Id, x.MarketId });
            e.HasAlternateKey(x => new { x.Id, x.MarketId, x.CustomerUserId }); // yorum FK'si için
            e.HasIndex(x => x.OrderNumber).IsUnique();
            e.HasIndex(x => new { x.CustomerUserId, x.ClientRequestId }).IsUnique();
            e.HasIndex(x => new { x.MarketId, x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.CustomerUserId, x.CreatedAt });
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            e.HasOne(x => x.Market).WithMany().HasForeignKey(x => x.MarketId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
            // Ödendi / iade ediliyor / iade edildi → PaidAt dolu
            e.ToTable(t => t.HasCheckConstraint("CK_Orders_Paid", "(PaymentStatus = 'Unpaid') = (PaidAt IS NULL)"));
        });

        b.Entity<OrderPayment>(e =>
        {
            e.Property(x => x.Provider).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Method).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.ConversationId).HasMaxLength(64);
            e.Property(x => x.ProviderToken).HasMaxLength(200);
            e.Property(x => x.PaymentPageUrl).HasMaxLength(500);
            e.Property(x => x.ProviderPaymentId).HasMaxLength(64);
            e.Property(x => x.ProviderTransactionId).HasMaxLength(64);
            e.Property(x => x.CardLast4).HasMaxLength(4);
            e.Property(x => x.CardAssociation).HasMaxLength(30);
            e.Property(x => x.ClientIp).HasMaxLength(45);
            e.Property(x => x.ErrorMessage).HasMaxLength(500);
            e.HasIndex(x => x.ProviderToken).IsUnique();
            e.HasIndex(x => x.ConversationId).IsUnique();
            e.HasIndex(x => new { x.OrderId, x.Status });
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasOne<Order>().WithMany(o => o.Payments)
                .HasForeignKey(x => new { x.OrderId, x.MarketId })
                .HasPrincipalKey(o => new { o.Id, o.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_OrderPayments_Amount", "Amount > 0"));
        });

        b.Entity<PaymentRefund>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.ProviderReference).HasMaxLength(64);
            e.Property(x => x.LastError).HasMaxLength(500);
            e.Property(x => x.ResolutionNote).HasMaxLength(500);
            e.HasIndex(x => x.PaymentId).IsUnique(); // ödeme başına tek (tam) iade → çift iade yok
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasIndex(x => x.OrderId);
            e.HasOne(x => x.Payment).WithOne(p => p.Refund).HasForeignKey<PaymentRefund>(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_PaymentRefunds_Amount", "Amount > 0"));
        });

        b.Entity<MarketWorkingHour>(e =>
        {
            e.ToTable("MarketWorkingHours", t =>
            {
                t.HasCheckConstraint("CK_MarketWorkingHours_Day", "DayOfWeek BETWEEN 0 AND 6");
                t.HasCheckConstraint("CK_MarketWorkingHours_Times", "IsClosed = 1 OR (OpenTime IS NOT NULL AND CloseTime IS NOT NULL)");
            });
            e.HasIndex(x => new { x.MarketId, x.DayOfWeek }).IsUnique(); // gün başına tek kayıt
            e.HasOne<Market>().WithMany().HasForeignKey(x => x.MarketId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Favorite>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.MarketId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Market).WithMany().HasForeignKey(x => x.MarketId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Review>(e =>
        {
            e.Property(x => x.Comment).HasMaxLength(500);
            e.Property(x => x.HiddenReason).HasMaxLength(300);
            e.HasIndex(x => x.OrderId).IsUnique(); // sipariş başına tek değerlendirme
            e.HasIndex(x => new { x.MarketId, x.IsVisible, x.DeletedAt, x.CreatedAt });
            e.HasIndex(x => new { x.CustomerUserId, x.CreatedAt });
            // Yorumun marketi ve müşterisi, siparişin marketi ve müşterisiyle aynı olmak ZORUNDA (DB seviyesinde)
            e.HasOne<Order>().WithMany()
                .HasForeignKey(x => new { x.OrderId, x.MarketId, x.CustomerUserId })
                .HasPrincipalKey(o => new { o.Id, o.MarketId, o.CustomerUserId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Reviews_Rating", "Rating BETWEEN 1 AND 5"));
        });

        b.Entity<ReviewAudit>(e =>
        {
            e.Property(x => x.Action).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.ActorType).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.OldComment).HasMaxLength(500);
            e.Property(x => x.NewComment).HasMaxLength(500);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.ReviewId, x.CreatedAt });
            e.HasOne<Review>().WithMany().HasForeignKey(x => x.ReviewId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CustomerAddress>(e =>
        {
            e.ToTable("Addresses");
            e.Property(x => x.Title).HasMaxLength(30);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.District).HasMaxLength(80);
            e.Property(x => x.Neighborhood).HasMaxLength(100);
            e.Property(x => x.Street).HasMaxLength(150);
            e.Property(x => x.BuildingNo).HasMaxLength(10);
            e.Property(x => x.ApartmentNo).HasMaxLength(10);
            e.Property(x => x.Floor).HasMaxLength(10);
            e.Property(x => x.Directions).HasMaxLength(300);
            e.Property(x => x.Latitude).HasPrecision(9, 6);
            e.Property(x => x.Longitude).HasPrecision(9, 6);
            e.HasIndex(x => new { x.UserId, x.IsDefault });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Notification>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150);
            e.Property(x => x.Message).HasMaxLength(1000);
            e.Property(x => x.EmailStatus).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
            e.HasIndex(x => new { x.EmailStatus, x.CreatedAt });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderItem>(e =>
        {
            e.Property(x => x.ProductNameSnapshot).HasMaxLength(200);
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.UnitPurchasePrice).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
            e.HasAlternateKey(x => new { x.Id, x.MarketProductId, x.MarketId });
            e.HasIndex(x => new { x.OrderId, x.MarketProductId }).IsUnique();
            e.HasIndex(x => new { x.MarketId, x.MarketProductId });
            e.HasOne<Order>().WithMany(o => o.Items)
                .HasForeignKey(x => new { x.OrderId, x.MarketId })
                .HasPrincipalKey(o => new { o.Id, o.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MarketProduct>().WithMany()
                .HasForeignKey(x => new { x.MarketProductId, x.MarketId })
                .HasPrincipalKey(m => new { m.Id, m.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_OrderItems_Qty", "Quantity > 0"));
        });

        b.Entity<StockReservation>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.ReleaseReason).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.OrderItemId, x.StockBatchId }).IsUnique();
            e.HasIndex(x => new { x.StockBatchId, x.Status });
            e.HasIndex(x => new { x.MarketId, x.Status });
            // Bileşik FK'ler: kalem ve parti AYNI market + AYNI ürüne ait olmak zorunda
            e.HasOne(x => x.OrderItem).WithMany()
                .HasForeignKey(x => new { x.OrderItemId, x.MarketProductId, x.MarketId })
                .HasPrincipalKey(i => new { i.Id, i.MarketProductId, i.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StockBatch>().WithMany()
                .HasForeignKey(x => new { x.StockBatchId, x.MarketProductId, x.MarketId })
                .HasPrincipalKey(s => new { s.Id, s.MarketProductId, s.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_StockReservations_Qty", "Quantity > 0"));
        });

        b.Entity<StockMovement>(e =>
        {
            e.Property(x => x.MovementType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.QuantityChange).HasPrecision(18, 3);
            e.Property(x => x.OnHandAfter).HasPrecision(18, 3);
            e.Property(x => x.Reason).HasMaxLength(250);
            e.HasIndex(x => new { x.MarketId, x.MarketProductId, x.CreatedAt });
            e.HasIndex(x => new { x.MarketId, x.CreatedAt });
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.SaleId);
            e.HasIndex(x => x.PurchaseId);
            e.HasIndex(x => x.StockReservationId).IsUnique(); // bir rezervasyon yalnızca bir kez stok hareketine dönüşür
            e.HasOne<Purchase>().WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);
            // Bileşik FK: hareketin partisi, ürünü ve marketi tutarlı
            e.HasOne<StockBatch>().WithMany()
                .HasForeignKey(x => new { x.StockBatchId, x.MarketProductId, x.MarketId })
                .HasPrincipalKey(s => new { s.Id, s.MarketProductId, s.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StockReservation>().WithMany().HasForeignKey(x => x.StockReservationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_StockMovements_Qty", "QuantityChange <> 0"));
        });

        b.Entity<OrderStatusHistory>(e =>
        {
            e.ToTable("OrderStatusHistory");
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ChangedByType).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasIndex(x => new { x.OrderId, x.CreatedAt });
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Sale>(e =>
        {
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.HasAlternateKey(x => new { x.Id, x.MarketId });
            e.HasIndex(x => x.OrderId).IsUnique();               // bir siparişten en fazla bir satış
            e.HasIndex(x => new { x.MarketId, x.SaleDate });
            e.HasIndex(x => new { x.MarketId, x.Source, x.SaleDate });
            e.HasIndex(x => new { x.MarketId, x.DeletedAt, x.SaleDate });
            e.HasOne<Market>().WithMany().HasForeignKey(x => x.MarketId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Sales_Total", "TotalAmount >= 0");
                t.HasCheckConstraint("CK_Sales_Source", "(Source = 'Online') = (OrderId IS NOT NULL)");
            });
        });

        b.Entity<SaleItem>(e =>
        {
            e.Property(x => x.ProductNameSnapshot).HasMaxLength(200);
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.UnitPurchasePrice).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
            e.HasIndex(x => x.SaleId);
            e.HasIndex(x => new { x.MarketId, x.MarketProductId });
            e.HasOne<Sale>().WithMany(s => s.Items)
                .HasForeignKey(x => new { x.SaleId, x.MarketId })
                .HasPrincipalKey(s => new { s.Id, s.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MarketProduct>().WithMany()
                .HasForeignKey(x => new { x.MarketProductId, x.MarketId })
                .HasPrincipalKey(m => new { m.Id, m.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_SaleItems_Qty", "Quantity > 0"));
        });

        // ---------- Cari hesaplar ----------
        b.Entity<CariAccount>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.TaxNumber).HasMaxLength(11);
            e.Property(x => x.TaxOffice).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasAlternateKey(x => new { x.Id, x.MarketId });
            e.HasIndex(x => new { x.MarketId, x.IsDeleted, x.Name });
            e.HasOne<Market>().WithMany().HasForeignKey(x => x.MarketId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CariMovement>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Debit).HasPrecision(18, 2);
            e.Property(x => x.Credit).HasPrecision(18, 2);
            e.Property(x => x.Description).HasMaxLength(300);
            e.HasIndex(x => new { x.MarketId, x.CariAccountId, x.MovementDate });
            e.HasIndex(x => x.PurchaseId);
            // Bileşik FK: hareket ve cari AYNI markete ait olmak zorunda
            e.HasOne<CariAccount>().WithMany()
                .HasForeignKey(x => new { x.CariAccountId, x.MarketId })
                .HasPrincipalKey(c => new { c.Id, c.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Purchase>().WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_CariMovements_Amounts", "Debit >= 0 AND Credit >= 0 AND (Debit > 0) <> (Credit > 0)");
            });
        });

        // ---------- Alış faturaları ----------
        b.Entity<Purchase>(e =>
        {
            e.Property(x => x.DocumentNo).HasMaxLength(50);
            e.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasAlternateKey(x => new { x.Id, x.MarketId });
            e.HasIndex(x => new { x.MarketId, x.DeletedAt, x.InvoiceDate });
            e.HasIndex(x => new { x.MarketId, x.CariAccountId });
            e.HasOne(x => x.CariAccount).WithMany()
                .HasForeignKey(x => new { x.CariAccountId, x.MarketId })
                .HasPrincipalKey(c => new { c.Id, c.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Purchases_Total", "TotalAmount >= 0"));
        });

        b.Entity<PurchaseItem>(e =>
        {
            e.Property(x => x.ProductNameSnapshot).HasMaxLength(200);
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Quantity).HasPrecision(18, 3);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.LineTotal).HasPrecision(18, 2);
            e.HasIndex(x => x.PurchaseId);
            e.HasIndex(x => new { x.MarketId, x.MarketProductId });
            e.HasOne<Purchase>().WithMany(p => p.Items)
                .HasForeignKey(x => new { x.PurchaseId, x.MarketId })
                .HasPrincipalKey(p => new { p.Id, p.MarketId })
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MarketProduct>().WithMany()
                .HasForeignKey(x => new { x.MarketProductId, x.MarketId })
                .HasPrincipalKey(m => new { m.Id, m.MarketId })
                .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_PurchaseItems_Qty", "Quantity > 0");
                t.HasCheckConstraint("CK_PurchaseItems_Price", "UnitPrice >= 0");
            });
        });
    }
}
