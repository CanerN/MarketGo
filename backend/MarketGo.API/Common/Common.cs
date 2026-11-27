using System.Data;
using System.Security.Claims;
using System.Text;
using MarketGo.API.Data;
using MarketGo.API.Entities;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Common;

public class BusinessException : Exception
{
    public int StatusCode { get; }
    public BusinessException(int statusCode, string message) : base(message) { StatusCode = statusCode; }
    public static BusinessException BadRequest(string m) => new(400, m);
    public static BusinessException Unauthorized(string m) => new(401, m);
    public static BusinessException Forbidden(string m) => new(403, m);
    public static BusinessException NotFound(string m) => new(404, m);
    public static BusinessException Conflict(string m) => new(409, m);
}

public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        int status;
        string title;
        if (ex is BusinessException be) { status = be.StatusCode; title = be.Message; }
        else if (TxRunner.IsDeadlock(ex)) { status = 503; title = "Sistem yoğun, lütfen işlemi tekrar deneyin."; log.LogWarning(ex, "Deadlock/lock timeout"); }
        else if (TxRunner.IsDuplicateKey(ex)) { status = 409; title = "Bu kayıt zaten mevcut."; }
        else { status = 500; title = "Beklenmeyen bir hata oluştu."; log.LogError(ex, "Unhandled exception"); }

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title }, ct);
        return true;
    }
}

/// <summary>Transaction + deadlock retry yardımcısı. Servisler transaction'ı kendileri açmaz.</summary>
public class TxRunner(AppDbContext db, ILogger<TxRunner> log)
{
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                var result = await work();
                await tx.CommitAsync();
                return result;
            }
            catch (Exception ex) when (IsDeadlock(ex) && attempt < 3)
            {
                log.LogWarning("Deadlock/lock timeout, tekrar deneniyor ({Attempt}/3)", attempt);
                db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(50, 200));
            }
        }
    }

    public Task RunAsync(Func<Task> work) => RunAsync<bool>(async () => { await work(); return true; });

    public static bool IsDeadlock(Exception ex) => HasMySqlCode(ex, 1213, 1205);
    public static bool IsDuplicateKey(Exception ex) => HasMySqlCode(ex, 1062);

    private static bool HasMySqlCode(Exception? ex, params int[] codes)
    {
        for (; ex != null; ex = ex.InnerException)
            if (ex is MySqlConnector.MySqlException m && codes.Contains(m.Number)) return true;
        return false;
    }
}

public static class Text
{
    /// <summary>Türkçe karakterleri sadeleştirir, yalnızca harf/rakam bırakır ("Süt 1 L" == "sut1l").</summary>
    public static string NormalizeName(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.Trim())
        {
            var c = ch switch
            {
                'ı' or 'İ' => 'i', 'ş' or 'Ş' => 's', 'ğ' or 'Ğ' => 'g',
                'ü' or 'Ü' => 'u', 'ö' or 'Ö' => 'o', 'ç' or 'Ç' => 'c',
                _ => char.ToLowerInvariant(ch)
            };
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    public static string? NormalizeBarcode(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var digits = new string(s.Where(char.IsDigit).ToArray());
        if (digits.Length < 8 || digits.Length > 14) throw BusinessException.BadRequest("Barkod 8-14 haneli rakamlardan oluşmalıdır.");
        return digits;
    }

    public static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static void ValidateQuantity(UnitType unit, decimal q)
    {
        if (q <= 0) throw BusinessException.BadRequest("Miktar sıfırdan büyük olmalıdır.");
        if (q > 100000) throw BusinessException.BadRequest("Miktar çok büyük.");
        if (decimal.Round(q, 3) != q) throw BusinessException.BadRequest("Miktar en fazla 3 ondalık basamak içerebilir.");
        if (unit == UnitType.Piece && q != decimal.Truncate(q)) throw BusinessException.BadRequest("Adet cinsinden ürünlerde miktar tam sayı olmalıdır.");
    }
}

/// <summary>Panel isteklerinde geçerli marketi TOKEN'dan değil VERİTABANINDAN çözer (market askıya alınınca yetki hemen düşer).</summary>
public class MarketContext(AppDbContext db, IHttpContextAccessor http)
{
    private Market? _market;

    public long UserId
    {
        get
        {
            var v = http.HttpContext?.User.FindFirstValue("sub");
            return long.TryParse(v, out var id) ? id : throw BusinessException.Unauthorized("Oturum bulunamadı.");
        }
    }

    public async Task<Market> RequireAsync()
    {
        if (_market != null) return _market;
        var m = await db.Markets.AsNoTracking().FirstOrDefaultAsync(x => x.OwnerUserId == UserId)
            ?? throw BusinessException.Forbidden("Bu hesaba bağlı bir market yok.");
        if (m.Status != MarketStatus.Approved)
            throw BusinessException.Forbidden(m.Status switch
            {
                MarketStatus.Pending => "Market başvurunuz henüz onaylanmadı.",
                MarketStatus.Rejected => "Market başvurunuz reddedildi.",
                _ => "Marketiniz askıya alındı."
            });
        return _market = m;
    }

    public async Task<long> MarketIdAsync() => (await RequireAsync()).Id;
}

public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public static class GeoMath
{
    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371;
        double ToRad(double d) => d * Math.PI / 180;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
