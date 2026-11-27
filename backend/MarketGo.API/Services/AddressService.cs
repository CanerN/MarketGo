using System.ComponentModel.DataAnnotations;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

public class AddressRequest
{
    [Required(ErrorMessage = "Adres başlığı gereklidir."), StringLength(30, MinimumLength = 2, ErrorMessage = "Adres başlığı 2-30 karakter olmalıdır.")]
    public string Title { get; set; } = "";
    [Required(ErrorMessage = "İl gereklidir."), StringLength(80)] public string City { get; set; } = "";
    [Required(ErrorMessage = "İlçe gereklidir."), StringLength(80)] public string District { get; set; } = "";
    [Required(ErrorMessage = "Mahalle gereklidir."), StringLength(100)] public string Neighborhood { get; set; } = "";
    [Required(ErrorMessage = "Cadde / sokak gereklidir."), StringLength(150)] public string Street { get; set; } = "";
    [Required(ErrorMessage = "Bina numarası gereklidir."), StringLength(10)] public string BuildingNo { get; set; } = "";
    [Required(ErrorMessage = "Daire numarası gereklidir."), StringLength(10)] public string ApartmentNo { get; set; } = "";
    [StringLength(10)] public string? Floor { get; set; }
    [StringLength(300)] public string? Directions { get; set; }
    [Range(-90, 90)] public decimal? Latitude { get; set; }
    [Range(-180, 180)] public decimal? Longitude { get; set; }
    public bool IsDefault { get; set; }
}

public record AddressDto(long Id, string Title, string City, string District, string Neighborhood, string Street, string BuildingNo,
    string ApartmentNo, string? Floor, string? Directions, decimal? Latitude, decimal? Longitude, bool IsDefault, string FullText);

public record DeliveryCheckDto(bool Deliverable, string? Reason, double? DistanceKm);

/// <summary>
/// Müşteri adresleri. Her işlem kullanıcının KENDİ adresleriyle sınırlıdır (başkasının adresi → 404).
/// 5 adres sınırı ve tek varsayılan adres, kullanıcı satırı kilitlenerek (SELECT ... FOR UPDATE) korunur:
/// aynı anda gelen iki ekleme isteği sırayla çalışır, sınır aşılamaz.
/// </summary>
public class AddressService(AppDbContext db, TxRunner tx)
{
    public const int MaxAddresses = 5;

    public async Task<List<AddressDto>> ListAsync(long userId) =>
        (await db.Addresses.AsNoTracking().Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id).ToListAsync()).Select(ToDto).ToList();

    public Task<AddressDto> CreateAsync(long userId, AddressRequest r) => tx.RunAsync(async () =>
    {
        await LockUserAsync(userId);
        var count = await db.Addresses.CountAsync(a => a.UserId == userId);
        if (count >= MaxAddresses)
            throw BusinessException.Conflict($"En fazla {MaxAddresses} adres kaydedebilirsiniz. Yeni adres eklemek için mevcut adreslerinizden birini silin.");

        var a = new CustomerAddress { UserId = userId };
        Apply(a, r);
        a.IsDefault = r.IsDefault || count == 0; // ilk adres otomatik varsayılan
        if (a.IsDefault) await ClearDefaultAsync(userId);
        db.Addresses.Add(a);
        await db.SaveChangesAsync();
        return ToDto(a);
    });

    public Task<AddressDto> UpdateAsync(long userId, long id, AddressRequest r) => tx.RunAsync(async () =>
    {
        await LockUserAsync(userId);
        var a = await FindAsync(userId, id);
        Apply(a, r);
        if (r.IsDefault && !a.IsDefault) { await ClearDefaultAsync(userId); a.IsDefault = true; }
        a.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ToDto(a);
    });

    /// <summary>Adres silinir. Geçmiş siparişler adresin kopyasını tuttuğu için etkilenmez.</summary>
    public Task DeleteAsync(long userId, long id) => tx.RunAsync(async () =>
    {
        await LockUserAsync(userId);
        var a = await FindAsync(userId, id);
        db.Addresses.Remove(a);
        await db.SaveChangesAsync();
        if (a.IsDefault)
        {
            var next = await db.Addresses.Where(x => x.UserId == userId).OrderBy(x => x.Id).FirstOrDefaultAsync();
            if (next != null) { next.IsDefault = true; await db.SaveChangesAsync(); }
        }
    });

    public Task<AddressDto> SetDefaultAsync(long userId, long id) => tx.RunAsync(async () =>
    {
        await LockUserAsync(userId);
        var a = await FindAsync(userId, id);
        await ClearDefaultAsync(userId);
        a.IsDefault = true;
        a.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ToDto(a);
    });

    /// <summary>Sipariş için: adres bu müşteriye ait olmalı.</summary>
    public async Task<CustomerAddress> GetOwnedAsync(long userId, long id) =>
        await db.Addresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId)
        ?? throw BusinessException.NotFound("Teslimat adresi bulunamadı. Lütfen kayıtlı adreslerinizden birini seçin.");

    /// <summary>
    /// Teslimat bölgesi kontrolü:
    ///  • Market eve teslimat yapmalı.
    ///  • Adres marketle aynı ilde olmalı.
    ///  • Market yarıçap belirlediyse (&gt; 0) ve iki tarafın konumu varsa: mesafe ≤ yarıçap.
    ///  • Adresin konumu yoksa mesafe ölçülemez → aynı ilçe şartı aranır.
    /// </summary>
    public static DeliveryCheckDto CheckDelivery(Market m, CustomerAddress a)
    {
        if (!m.HomeDeliveryEnabled) return new(false, "Bu market eve teslimat hizmeti sunmuyor.", null);
        if (Text.NormalizeName(m.City) != Text.NormalizeName(a.City))
            return new(false, $"Bu market yalnızca {m.City} ilinde teslimat yapıyor.", null);
        if (m.DeliveryRadiusKm <= 0) return new(true, null, null);

        var marketHasLocation = m.Latitude != 0 || m.Longitude != 0;
        if (marketHasLocation && a.Latitude != null && a.Longitude != null)
        {
            var km = Math.Round(GeoMath.DistanceKm((double)a.Latitude, (double)a.Longitude, (double)m.Latitude, (double)m.Longitude), 2);
            return km <= (double)m.DeliveryRadiusKm
                ? new(true, null, km)
                : new(false, $"Adresiniz marketin teslimat bölgesi dışında ({km:0.#} km; market en fazla {m.DeliveryRadiusKm:0.#} km'ye teslimat yapıyor).", km);
        }
        if (Text.NormalizeName(m.District) == Text.NormalizeName(a.District)) return new(true, null, null);
        return new(false, $"Adresinizin konumu kayıtlı olmadığı için mesafe ölçülemedi; bu market konumsuz adreslerde yalnızca {m.District} ilçesine teslimat yapıyor. " +
                          "Profilinizde adresi düzenleyip \"Mevcut Konumumu Kullan\" ile konum ekleyebilirsiniz.", null);
    }

    public static string FullText(CustomerAddress a)
    {
        var parts = new List<string>
        {
            $"{a.Neighborhood.Trim()} Mah.".Replace("Mah. Mah.", "Mah."),
            a.Street.Trim(),
            $"No: {a.BuildingNo.Trim()}"
        };
        if (!string.IsNullOrWhiteSpace(a.Floor)) parts.Add($"Kat: {a.Floor.Trim()}");
        parts.Add($"Daire: {a.ApartmentNo.Trim()}");
        var text = string.Join(", ", parts);
        if (!string.IsNullOrWhiteSpace(a.Directions)) text += $" ({a.Directions.Trim()})";
        return text;
    }

    // ---- yardımcılar ----
    private Task LockUserAsync(long userId) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT Id FROM Users WHERE Id = {userId} FOR UPDATE");

    private Task ClearDefaultAsync(long userId) =>
        db.Addresses.Where(a => a.UserId == userId && a.IsDefault).ExecuteUpdateAsync(s => s.SetProperty(a => a.IsDefault, false));

    private async Task<CustomerAddress> FindAsync(long userId, long id) =>
        await db.Addresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId)
        ?? throw BusinessException.NotFound("Adres bulunamadı.");

    private static string Clean(string s) => s.Trim();
    private static string? CleanOpt(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Apply(CustomerAddress a, AddressRequest r)
    {
        if ((r.Latitude == null) != (r.Longitude == null))
            throw BusinessException.BadRequest("Konum bilgisi eksik: enlem ve boylam birlikte gönderilmelidir.");
        a.Title = Clean(r.Title);
        a.City = Clean(r.City);
        a.District = Clean(r.District);
        a.Neighborhood = Clean(r.Neighborhood);
        a.Street = Clean(r.Street);
        a.BuildingNo = Clean(r.BuildingNo);
        a.ApartmentNo = Clean(r.ApartmentNo);
        a.Floor = CleanOpt(r.Floor);
        a.Directions = CleanOpt(r.Directions);
        a.Latitude = r.Latitude == null ? null : Math.Round(r.Latitude.Value, 6);
        a.Longitude = r.Longitude == null ? null : Math.Round(r.Longitude.Value, 6);
        if (new[] { a.Title, a.City, a.District, a.Neighborhood, a.Street, a.BuildingNo, a.ApartmentNo }.Any(string.IsNullOrWhiteSpace))
            throw BusinessException.BadRequest("Adresin zorunlu alanlarını doldurun.");
    }

    public static AddressDto ToDto(CustomerAddress a) => new(a.Id, a.Title, a.City, a.District, a.Neighborhood, a.Street, a.BuildingNo,
        a.ApartmentNo, a.Floor, a.Directions, a.Latitude, a.Longitude, a.IsDefault, FullText(a));
}
