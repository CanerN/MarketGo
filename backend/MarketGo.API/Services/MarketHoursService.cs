using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Services;

public class DayHoursRequest
{
    [Range(0, 6)] public int DayOfWeek { get; set; }
    public bool IsClosed { get; set; }
    /// <summary>"HH:mm" (yerel saat)</summary>
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Saat SS:dd biçiminde olmalıdır (ör. 08:00).")] public string? OpenTime { get; set; }
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Saat SS:dd biçiminde olmalıdır (ör. 23:00).")] public string? CloseTime { get; set; }
}

public class WorkingHoursRequest
{
    [Required, MinLength(7, ErrorMessage = "Haftanın 7 günü gönderilmelidir."), MaxLength(7)] public List<DayHoursRequest> Days { get; set; } = new();
}

public class TemporaryCloseRequest
{
    /// <summary>"open" (geçici kapanışı kaldır), "untilNextOpening" (bir sonraki açılışa kadar), "indefinite" (elle açılana kadar).</summary>
    [Required] public string Mode { get; set; } = "open";
}

public record DayHoursDto(int DayOfWeek, string DayName, string? OpenTime, string? CloseTime, bool IsClosed, bool Overnight);

/// <param name="State">Open, Closed, TemporarilyClosed, NotAcceptingOrders, Unavailable</param>
/// <param name="ClosesAt">Açıksa kapanış (UTC).</param>
/// <param name="NextOpenAt">Kapalıysa bir sonraki açılış (UTC).</param>
public record MarketStatusDto(string State, string Label, string? Detail, bool CanOrder, DateTime? ClosesAt, DateTime? NextOpenAt, bool HasSchedule);

public record WorkingHoursDto(MarketStatusDto Status, bool HasSchedule, List<DayHoursDto> Days, bool IsTemporarilyClosed, DateTime? TemporarilyClosedUntil);

/// <summary>
/// Çalışma saatleri ve "şu an açık mı?" hesabı. Saatler Türkiye saatine göre yorumlanır; veritabanındaki zaman damgaları UTC kalır.
/// Çalışma saati hiç girilmemiş market (eski kayıtlar) her zaman açık kabul edilir — mevcut davranış bozulmaz.
/// </summary>
public class MarketHoursService(AppDbContext db, TxRunner tx)
{
    public static readonly string[] DayNames = ["Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi"];
    private static readonly TimeZoneInfo Tz = FindTurkey();

    private static TimeZoneInfo FindTurkey()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* sonraki */ }
        return TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "Türkiye", "Türkiye");
    }

    public static DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Tz);
    public static DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Tz);

    // ===================== Hesap (saf fonksiyonlar) =====================

    /// <summary>Verilen yerel günden başlayarak çalışma aralıkları (yerel saat). Gece yarısını aşan aralık ertesi güne taşar.</summary>
    private static IEnumerable<(DateTime Start, DateTime End)> Intervals(IReadOnlyCollection<MarketWorkingHour> hours, DateTime localDay, int fromDay, int toDay)
    {
        for (var d = fromDay; d <= toDay; d++)
        {
            var date = localDay.Date.AddDays(d);
            var h = hours.FirstOrDefault(x => x.DayOfWeek == date.DayOfWeek);
            if (h == null || h.IsClosed || h.OpenTime == null || h.CloseTime == null) continue;
            var start = date + h.OpenTime.Value.ToTimeSpan();
            var end = h.CloseTime > h.OpenTime ? date + h.CloseTime.Value.ToTimeSpan()
                : h.CloseTime == h.OpenTime ? start.AddDays(1)                      // 24 saat açık
                : date.AddDays(1) + h.CloseTime.Value.ToTimeSpan();                  // ertesi güne taşan
            yield return (start, end);
        }
    }

    /// <summary>Yerel saate göre açık mı, ne zaman kapanır / açılır.</summary>
    public static (bool Open, DateTime? ClosesLocal, DateTime? NextOpenLocal) Evaluate(IReadOnlyCollection<MarketWorkingHour> hours, DateTime nowLocal)
    {
        var iv = Intervals(hours, nowLocal, -1, 8).OrderBy(i => i.Start).ToList();
        var idx = iv.FindIndex(i => i.Start <= nowLocal && nowLocal < i.End);
        if (idx >= 0)
        {
            var end = iv[idx].End;
            for (var k = idx + 1; k < iv.Count && iv[k].Start <= end; k++) end = iv[k].End > end ? iv[k].End : end; // bitişik aralıklar
            return (true, end, null);
        }
        var next = iv.FirstOrDefault(i => i.Start > nowLocal);
        return (false, null, next == default ? null : next.Start);
    }

    public static MarketStatusDto Status(Market m, IReadOnlyCollection<MarketWorkingHour> hours, DateTime nowUtc)
    {
        var hasSchedule = hours.Count > 0;
        var nowLocal = ToLocal(nowUtc);
        if (m.Status != MarketStatus.Approved)
            return new("Unavailable", "Sipariş verilemez", "Market şu anda platformda hizmet vermiyor.", false, null, null, hasSchedule);

        var (open, closes, nextOpen) = hasSchedule ? Evaluate(hours, nowLocal) : (true, null, null);

        if (m.IsTemporarilyClosed && (m.TemporarilyClosedUntil == null || m.TemporarilyClosedUntil > nowUtc))
        {
            DateTime? reopen = null;
            if (m.TemporarilyClosedUntil != null)
            {
                var untilLocal = ToLocal(m.TemporarilyClosedUntil.Value);
                var e = hasSchedule ? Evaluate(hours, untilLocal) : (true, null, null);
                reopen = e.Item1 ? untilLocal : e.Item3;
            }
            return new("TemporarilyClosed", "Geçici olarak kapalı", reopen == null ? null : $"Açılış: {When(reopen.Value, nowLocal)}",
                false, null, reopen == null ? null : ToUtc(reopen.Value), hasSchedule);
        }
        if (!m.IsAcceptingOrders)
            return new("NotAcceptingOrders", "Geçici olarak sipariş almıyor", null, false, null, null, hasSchedule);
        if (!open)
            return new("Closed", "Kapalı", nextOpen == null ? "Çalışma saati tanımlı gün yok." : $"Açılış: {When(nextOpen.Value, nowLocal)}",
                false, null, nextOpen == null ? null : ToUtc(nextOpen.Value), hasSchedule);
        return new("Open", "Açık", closes == null ? null : $"Kapanış: {When(closes.Value, nowLocal)}", true,
            closes == null ? null : ToUtc(closes.Value), null, hasSchedule);
    }

    /// <summary>"23:00", "yarın 08:00", "Pazartesi 08:00"</summary>
    private static string When(DateTime local, DateTime nowLocal)
    {
        var t = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        var days = (local.Date - nowLocal.Date).Days;
        return days switch { 0 => t, 1 => $"yarın {t}", _ => $"{DayNames[(int)local.DayOfWeek]} {t}" };
    }

    // ===================== Veri =====================

    public async Task<MarketStatusDto> StatusAsync(Market m) =>
        Status(m, await db.MarketWorkingHours.AsNoTracking().Where(h => h.MarketId == m.Id).ToListAsync(), DateTime.UtcNow);

    public async Task<Dictionary<long, MarketStatusDto>> StatusManyAsync(IReadOnlyCollection<Market> markets)
    {
        var ids = markets.Select(m => m.Id).ToList();
        var all = await db.MarketWorkingHours.AsNoTracking().Where(h => ids.Contains(h.MarketId)).ToListAsync();
        var now = DateTime.UtcNow;
        return markets.ToDictionary(m => m.Id, m => Status(m, all.Where(h => h.MarketId == m.Id).ToList(), now));
    }

    /// <summary>Sipariş oluşturma kuralı (backend): kapalı / geçici kapalı / sipariş almıyor → 409.</summary>
    public async Task EnsureCanOrderAsync(Market m)
    {
        var s = await StatusAsync(m);
        if (s.CanOrder) return;
        throw BusinessException.Conflict(s.State switch
        {
            "Closed" => $"Market şu anda kapalı, sipariş verilemez.{(s.Detail != null ? $" {s.Detail}." : "")}",
            "TemporarilyClosed" => $"Market geçici olarak kapalı, sipariş verilemez.{(s.Detail != null ? $" {s.Detail}." : "")}",
            "NotAcceptingOrders" => "Bu market şu anda sipariş almıyor.",
            _ => "Bu markete şu anda sipariş verilemez."
        });
    }

    public async Task<WorkingHoursDto> GetAsync(long marketId)
    {
        var m = await db.Markets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == marketId) ?? throw BusinessException.NotFound("Market bulunamadı.");
        var hours = await db.MarketWorkingHours.AsNoTracking().Where(h => h.MarketId == marketId).ToListAsync();
        var days = Enumerable.Range(0, 7).Select(d =>
        {
            var h = hours.FirstOrDefault(x => (int)x.DayOfWeek == d);
            return h == null
                ? new DayHoursDto(d, DayNames[d], null, null, true, false)
                : new DayHoursDto(d, DayNames[d], h.OpenTime?.ToString("HH:mm"), h.CloseTime?.ToString("HH:mm"), h.IsClosed,
                    !h.IsClosed && h.CloseTime <= h.OpenTime);
        }).ToList();
        var tempActive = m.IsTemporarilyClosed && (m.TemporarilyClosedUntil == null || m.TemporarilyClosedUntil > DateTime.UtcNow);
        return new WorkingHoursDto(Status(m, hours, DateTime.UtcNow), hours.Count > 0, days, tempActive,
            m.TemporarilyClosedUntil == null ? null : DateTime.SpecifyKind(m.TemporarilyClosedUntil.Value, DateTimeKind.Utc));
    }

    /// <summary>Haftanın 7 günü tek seferde kaydedilir (transaction içinde değiştir-yaz; (MarketId, DayOfWeek) UNIQUE).</summary>
    public Task<WorkingHoursDto> SaveAsync(long marketId, WorkingHoursRequest r) => tx.RunAsync(async () =>
    {
        if (r.Days.Select(d => d.DayOfWeek).Distinct().Count() != 7)
            throw BusinessException.BadRequest("Her gün için tam olarak bir kayıt gönderilmelidir.");
        var rows = r.Days.OrderBy(d => d.DayOfWeek).Select(d =>
        {
            if (d.IsClosed) return new MarketWorkingHour { MarketId = marketId, DayOfWeek = (DayOfWeek)d.DayOfWeek, IsClosed = true };
            if (string.IsNullOrEmpty(d.OpenTime) || string.IsNullOrEmpty(d.CloseTime))
                throw BusinessException.BadRequest($"{DayNames[d.DayOfWeek]} için açılış ve kapanış saati girin ya da günü kapalı işaretleyin.");
            return new MarketWorkingHour
            {
                MarketId = marketId, DayOfWeek = (DayOfWeek)d.DayOfWeek, IsClosed = false,
                OpenTime = TimeOnly.ParseExact(d.OpenTime, "HH:mm", CultureInfo.InvariantCulture),
                CloseTime = TimeOnly.ParseExact(d.CloseTime, "HH:mm", CultureInfo.InvariantCulture)
            };
        }).ToList();

        await db.MarketWorkingHours.Where(h => h.MarketId == marketId).ExecuteDeleteAsync();
        db.MarketWorkingHours.AddRange(rows);
        await db.SaveChangesAsync();
        return await GetAsync(marketId);
    });

    /// <summary>Geçici kapanış. Sipariş OLUŞTURMAYI engeller; mevcut siparişlerin yönetimine dokunmaz.</summary>
    public async Task<WorkingHoursDto> SetTemporaryCloseAsync(long marketId, string mode)
    {
        var m = await db.Markets.FirstAsync(x => x.Id == marketId);
        var hours = await db.MarketWorkingHours.AsNoTracking().Where(h => h.MarketId == marketId).ToListAsync();
        switch (mode)
        {
            case "open":
                m.IsTemporarilyClosed = false; m.TemporarilyClosedUntil = null; break;
            case "indefinite":
                m.IsTemporarilyClosed = true; m.TemporarilyClosedUntil = null; break;
            case "untilNextOpening":
                if (hours.Count == 0) throw BusinessException.BadRequest("Önce çalışma saatlerini kaydedin ya da \"Süresiz kapat\"ı kullanın.");
                // Şu an açıksa bu aralığın sonundan sonraki ilk açılış; kapalıysa bir sonraki açılış
                var nowLocal = ToLocal(DateTime.UtcNow);
                var e = Evaluate(hours, nowLocal);
                var next = e.Open ? Evaluate(hours, e.ClosesLocal!.Value).NextOpenLocal : e.NextOpenLocal;
                if (next == null) throw BusinessException.BadRequest("Bir sonraki açılış bulunamadı; \"Süresiz kapat\"ı kullanın.");
                m.IsTemporarilyClosed = true; m.TemporarilyClosedUntil = ToUtc(next.Value); break;
            default: throw BusinessException.BadRequest("Geçersiz seçim.");
        }
        m.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return await GetAsync(marketId);
    }
}
