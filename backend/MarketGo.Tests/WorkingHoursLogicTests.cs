using MarketGo.API.Entities;
using MarketGo.API.Services;
using Xunit;

namespace MarketGo.Tests;

/// <summary>Çalışma saati hesabı (saf fonksiyon, veritabanı gerekmez).</summary>
public class WorkingHoursLogicTests
{
    private static MarketWorkingHour Day(DayOfWeek d, string? open, string? close) => open == null
        ? new MarketWorkingHour { DayOfWeek = d, IsClosed = true }
        : new MarketWorkingHour { DayOfWeek = d, OpenTime = TimeOnly.Parse(open), CloseTime = TimeOnly.Parse(close!) };

    // 2026-11-16 Pazartesi
    private static DateTime Local(int day, int h, int m = 0) => new(2026, 11, 16 + day, h, m, 0);

    private static readonly List<MarketWorkingHour> Week =
    [
        Day(DayOfWeek.Monday, "08:00", "23:00"), Day(DayOfWeek.Tuesday, "08:00", "23:00"), Day(DayOfWeek.Wednesday, "08:00", "23:00"),
        Day(DayOfWeek.Thursday, "08:00", "23:00"), Day(DayOfWeek.Friday, "18:00", "02:00"), Day(DayOfWeek.Saturday, "09:00", "00:00"),
        Day(DayOfWeek.Sunday, null, null)
    ];

    [Fact]
    public void Normal_gun_acik_ve_kapanis_saati_dogru()
    {
        var (open, closes, _) = MarketHoursService.Evaluate(Week, Local(0, 10));
        Assert.True(open);
        Assert.Equal(Local(0, 23), closes);
    }

    [Fact]
    public void Kapanistan_sonra_kapali_ve_ertesi_sabah_acilir()
    {
        var (open, _, next) = MarketHoursService.Evaluate(Week, Local(0, 23, 30));
        Assert.False(open);
        Assert.Equal(Local(1, 8), next);
    }

    [Fact]
    public void Gece_yarisini_asan_aralik_ertesi_gun_02_00_a_kadar_acik()
    {
        // Cuma 18:00–02:00 → Cumartesi 01:30 hâlâ açık, 02:00'de kapanır
        var (open, closes, _) = MarketHoursService.Evaluate(Week, Local(5, 1, 30));
        Assert.True(open);
        Assert.Equal(Local(5, 2), closes);
    }

    [Fact]
    public void Gece_yarisini_asan_araligin_bitisinden_sonra_kapali()
    {
        // Cumartesi 03:00: Cuma aralığı bitti, Cumartesi 09:00'da açılır
        var (open, _, next) = MarketHoursService.Evaluate(Week, Local(5, 3));
        Assert.False(open);
        Assert.Equal(Local(5, 9), next);
    }

    [Fact]
    public void Kapanis_00_00_gece_yarisina_kadar_acik_sayilir()
    {
        var (open, closes, _) = MarketHoursService.Evaluate(Week, Local(5, 23, 59));
        Assert.True(open);
        Assert.Equal(Local(6, 0), closes);
    }

    [Fact]
    public void Kapali_gunde_bir_sonraki_acilis_pazartesi()
    {
        var (open, _, next) = MarketHoursService.Evaluate(Week, Local(6, 12)); // Pazar
        Assert.False(open);
        Assert.Equal(Local(7, 8), next);
    }

    [Fact]
    public void Acilis_ve_kapanis_ayni_ise_24_saat_acik()
    {
        var all = Enumerable.Range(0, 7).Select(d => Day((DayOfWeek)d, "00:00", "00:00")).ToList();
        var (open, _, _) = MarketHoursService.Evaluate(all, Local(2, 3));
        Assert.True(open);
    }

    [Fact]
    public void Hic_acik_gun_yoksa_kapali_ve_acilis_yok()
    {
        var none = Enumerable.Range(0, 7).Select(d => Day((DayOfWeek)d, null, null)).ToList();
        var (open, _, next) = MarketHoursService.Evaluate(none, Local(0, 12));
        Assert.False(open);
        Assert.Null(next);
    }

    [Fact]
    public void Turkiye_saati_UTC_artı_3()
    {
        var local = MarketHoursService.ToLocal(new DateTime(2026, 11, 16, 7, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateTime(2026, 11, 16, 10, 0, 0), local);
    }
}
