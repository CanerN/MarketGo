using MarketGo.API.Common;
using MarketGo.API.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Data;

public static class DbSeeder
{
    private static readonly string[] Categories =
    [
        "Meyve ve Sebze", "Süt ve Süt Ürünleri", "Kahvaltılık", "Ekmek ve Unlu Mamuller", "Temel Gıda", "Alkolsüz İçecekler",
        "Atıştırmalıklar", "Çikolata ve Şekerleme", "Temizlik Ürünleri", "Kişisel Bakım", "Ev İhtiyaçları", "Evcil Hayvan Ürünleri"
    ];

    // Not: Ortak ürün kataloğu kaldırıldı. Her market kendi ürünlerini panelden ekler; burada yalnızca kategoriler ve admin oluşur.

    public static async Task SeedAsync(IServiceProvider sp, IConfiguration cfg, ILogger log)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        var roles = sp.GetRequiredService<RoleManager<Role>>();
        var users = sp.GetRequiredService<UserManager<User>>();

        foreach (var r in RoleNames.All)
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new Role(r));

        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(Categories.Select((n, i) => new Category { Name = n, SortOrder = i + 1 }));
            await db.SaveChangesAsync();
        }

        var email = cfg["Seed:AdminEmail"];
        var pass = cfg["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(pass))
            log.LogWarning("Seed:AdminEmail / Seed:AdminPassword tanımlı değil, admin hesabı oluşturulmadı (user-secrets ile tanımlayın).");
        else if (await users.FindByEmailAsync(email) == null)
        {
            var admin = new User { UserName = email, Email = email, FullName = "Sistem Yöneticisi", EmailConfirmed = true };
            var res = await users.CreateAsync(admin, pass);
            if (res.Succeeded) await users.AddToRoleAsync(admin, RoleNames.Admin);
            else log.LogError("Admin oluşturulamadı: {Errors}", string.Join(" ", res.Errors.Select(e => e.Description)));
        }
    }
}
