using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using MarketGo.API.Common;
using MarketGo.API.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace MarketGo.API.Services;

/// <summary>Identity hata mesajlarının Türkçesi (kayıt formunda gösterilenler).</summary>
public class TurkishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"Şifre en az {length} karakter olmalıdır." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "Şifre en az 1 rakam içermelidir." };
    public override IdentityError PasswordRequiresUpper() => new() { Code = nameof(PasswordRequiresUpper), Description = "Şifre en az 1 büyük harf içermelidir." };
    public override IdentityError PasswordRequiresLower() => new() { Code = nameof(PasswordRequiresLower), Description = "Şifre en az 1 küçük harf içermelidir." };
    public override IdentityError PasswordRequiresNonAlphanumeric() => new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "Şifre en az 1 özel karakter içermelidir." };
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = $"'{email}' adresiyle kayıtlı bir hesap zaten var." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = $"'{userName}' adresiyle kayıtlı bir hesap zaten var." };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = $"'{email}' geçerli bir e-posta adresi değil." };
}

public class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "no-reply@marketgo.local";
    public string FromName { get; set; } = "MarketGo";
}

/// <summary>
/// Kayıt öncesi e-posta doğrulama: 6 haneli kod üretir, e-postayla gönderir ve doğrular.
/// Kodlar bellekte (IMemoryCache) hash'lenmiş olarak tutulur; 10 dk geçerli, en fazla 5 hatalı deneme.
/// Smtp:Host tanımlı değilse kod e-posta yerine API loguna yazılır (geliştirme).
/// </summary>
public class EmailVerificationService(IMemoryCache cache, IOptions<SmtpOptions> smtp, UserManager<User> users,
    ILogger<EmailVerificationService> log)
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private const int MaxAttempts = 5;

    private sealed class Entry
    {
        public required string CodeHash { get; init; }
        public required DateTime SentAt { get; init; }
        public int FailedAttempts { get; set; }
    }

    public const string PurposeRegister = "register";
    public const string PurposeChangeEmail = "change-email";

    private static string Key(string email, string purpose = PurposeRegister) => $"email-code:{purpose}:" + email.Trim().ToLowerInvariant();

    public async Task SendCodeAsync(string email, string purpose = PurposeRegister)
    {
        email = email.Trim();
        if (await users.FindByEmailAsync(email) != null)
            throw BusinessException.Conflict("Bu e-posta adresiyle kayıtlı bir hesap zaten var.");

        if (cache.TryGetValue(Key(email, purpose), out Entry? existing) && existing != null)
        {
            var wait = existing.SentAt + ResendCooldown - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
                throw new BusinessException(429, $"Yeni kod istemek için {Math.Ceiling(wait.TotalSeconds)} saniye bekleyin.");
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        cache.Set(Key(email, purpose), new Entry { CodeHash = TokenService.Hash(code), SentAt = DateTime.UtcNow }, CodeLifetime);

        await SendMailAsync(email, code, purpose);
    }

    /// <summary>Kodu kontrol eder. consume=true ise başarılı doğrulamadan sonra kodu siler (kayıt anında).</summary>
    public void Verify(string email, string? code, bool consume, string purpose = PurposeRegister)
    {
        var key = Key(email, purpose);
        if (!cache.TryGetValue(key, out Entry? entry) || entry == null)
            throw BusinessException.BadRequest("Doğrulama kodu bulunamadı veya süresi doldu. Lütfen yeni kod isteyin.");

        if (string.IsNullOrWhiteSpace(code) || TokenService.Hash(code.Trim()) != entry.CodeHash)
        {
            entry.FailedAttempts++;
            if (entry.FailedAttempts >= MaxAttempts)
            {
                cache.Remove(key);
                throw BusinessException.BadRequest("Çok fazla hatalı deneme. Lütfen yeni kod isteyin.");
            }
            throw BusinessException.BadRequest($"Doğrulama kodu hatalı. Kalan deneme: {MaxAttempts - entry.FailedAttempts}");
        }

        if (consume) cache.Remove(key);
    }

    public void Consume(string email, string purpose = PurposeRegister) => cache.Remove(Key(email, purpose));

    private async Task SendMailAsync(string email, string code, string purpose)
    {
        var o = smtp.Value;
        if (string.IsNullOrWhiteSpace(o.Host))
        {
            log.LogWarning("SMTP tanımlı değil (Smtp:Host). {Email} için e-posta doğrulama kodu: {Code}", email, code);
            return;
        }

        using var msg = new MailMessage
        {
            From = new MailAddress(o.From, o.FromName),
            Subject = "MarketGo e-posta doğrulama kodunuz",
            Body = $"Merhaba,\n\n{(purpose == PurposeChangeEmail ? "MarketGo hesabınızın e-posta adresini bu adresle değiştirmek" : "MarketGo kaydınızı tamamlamak")} için doğrulama kodunuz: {code}\n\n" +
                   "Kod 10 dakika geçerlidir. Bu isteği siz yapmadıysanız bu e-postayı dikkate almayın.",
        };
        msg.To.Add(email);

        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl };
        if (!string.IsNullOrEmpty(o.User)) client.Credentials = new NetworkCredential(o.User, o.Password);

        try { await client.SendMailAsync(msg); }
        catch (Exception ex)
        {
            cache.Remove(Key(email, purpose));
            log.LogError(ex, "Doğrulama e-postası gönderilemedi: {Email}", email);
            throw new BusinessException(503, "Doğrulama e-postası gönderilemedi. Lütfen daha sonra tekrar deneyin.");
        }
    }
}
