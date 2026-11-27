using System.Globalization;
using System.Text.Json;
using MarketGo.API.Common;
using Microsoft.Extensions.Caching.Memory;

namespace MarketGo.API.Services;

public record ReverseGeocodeDto(string? City, string? District, string? Neighborhood, string? Street, string? BuildingNo, string? DisplayName);

/// <summary>
/// Ters geocoding (koordinat → adres) — OpenStreetMap Nominatim. Tarayıcı yerine sunucu üzerinden çağrılır:
/// Nominatim kullanım kuralı (tanımlı User-Agent, düşük istek sayısı) sağlanır ve sonuçlar 1 gün önbelleğe alınır.
/// Kullanıcıya ait hiçbir bilgi (e-posta, ad) gönderilmez; yalnızca koordinat.
/// </summary>
public class GeoService(IHttpClientFactory http, IMemoryCache cache, ILogger<GeoService> log)
{
    public const string ClientName = "nominatim";

    public async Task<ReverseGeocodeDto> ReverseAsync(double lat, double lng)
    {
        if (lat is < -90 or > 90 || lng is < -180 or > 180) throw BusinessException.BadRequest("Geçersiz konum.");
        var key = $"rev:{lat:0.0000}:{lng:0.0000}";
        if (cache.TryGetValue(key, out ReverseGeocodeDto? hit) && hit != null) return hit;

        JsonElement root;
        try
        {
            var url = string.Create(CultureInfo.InvariantCulture,
                $"reverse?format=jsonv2&lat={lat:0.000000}&lon={lng:0.000000}&zoom=18&addressdetails=1&accept-language=tr");
            using var res = await http.CreateClient(ClientName).GetAsync(url);
            res.EnsureSuccessStatusCode();
            root = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Ters geocoding başarısız");
            throw new BusinessException(503, "Konumunuzun adresi şu anda bulunamadı. Lütfen adresi elle girin.");
        }

        if (!root.TryGetProperty("address", out var a))
            throw BusinessException.NotFound("Bu konum için adres bulunamadı. Lütfen adresi elle girin.");
        string? P(params string[] names)
        {
            foreach (var n in names)
                if (a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()))
                    return v.GetString()!.Trim();
            return null;
        }

        var city = P("province", "state", "city");
        var district = P("town", "county", "city_district", "district", "municipality");
        if (district == null) { var c = P("city"); if (c != null && c != city) district = c; }
        var neighborhood = P("suburb", "neighbourhood", "quarter", "village", "hamlet");
        if (neighborhood != null)
            foreach (var suffix in new[] { " Mahallesi", " Mah.", " Mh." })
                if (neighborhood.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) neighborhood = neighborhood[..^suffix.Length].Trim();

        var dto = new ReverseGeocodeDto(city, district, neighborhood, P("road", "pedestrian", "footway", "street"), P("house_number"),
            root.TryGetProperty("display_name", out var dn) ? dn.GetString() : null);
        cache.Set(key, dto, TimeSpan.FromDays(1));
        return dto;
    }
}
