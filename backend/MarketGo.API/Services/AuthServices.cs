using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MarketGo.API.Services;

public class JwtOptions
{
    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "MarketGo";
    public string Audience { get; set; } = "MarketGo";
    public int AccessMinutes { get; set; } = 15;
    public int RefreshDays { get; set; } = 14;
}

public class TokenService(IOptions<JwtOptions> options)
{
    private readonly JwtOptions _o = options.Value;
    public int AccessSeconds => _o.AccessMinutes * 60;

    public string CreateAccessToken(User user, IEnumerable<string> roles)
    {
        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("email", user.Email ?? ""),
            new("name", user.FullName),
        };
        claims.AddRange(roles.Select(r => new Claim("role", r)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_o.Key));
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _o.Issuer,
            Audience = _o.Audience,
            Expires = DateTime.UtcNow.AddMinutes(_o.AccessMinutes),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public (string Raw, RefreshToken Entity) CreateRefreshToken(long userId, string? ip)
    {
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(48)).ToLowerInvariant();
        var entity = new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(raw),
            ExpiresAt = DateTime.UtcNow.AddDays(_o.RefreshDays),
            CreatedByIp = ip
        };
        return (raw, entity);
    }

    public static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();

    public DateTime RefreshExpiry => DateTime.UtcNow.AddDays(_o.RefreshDays);
}

public class AuthService(UserManager<User> users, AppDbContext db, TokenService tokens, TxRunner tx,
    EmailVerificationService emailCodes)
{
    public async Task<AuthResult> RegisterCustomerAsync(RegisterCustomerRequest r, string? ip)
    {
        emailCodes.Verify(r.Email, r.EmailCode, consume: false);
        var user = NewUser(r);
        await CreateUserAsync(user, r.Password, RoleNames.Customer);
        emailCodes.Consume(r.Email); // kod yalnızca kayıt başarılı olunca silinir
        return await IssueAsync(user, ip);
    }

    public async Task<AuthResult> RegisterOwnerAsync(RegisterOwnerRequest r, string? ip)
    {
        emailCodes.Verify(r.Email, r.EmailCode, consume: false);
        // Kullanıcı + market başvurusu tek transaction
        var user = await tx.RunAsync(async () =>
        {
            var u = NewUser(r);
            await CreateUserAsync(u, r.Password, RoleNames.MarketOwner);
            db.Markets.Add(new Market
            {
                OwnerUserId = u.Id,
                Name = r.MarketName.Trim(),
                Description = r.Description,
                Phone = r.MarketPhone.Trim(),
                City = r.City.Trim(),
                District = r.District.Trim(),
                AddressLine = r.AddressLine.Trim(),
                Latitude = r.Latitude,
                Longitude = r.Longitude,
                Status = MarketStatus.Pending
            });
            await db.SaveChangesAsync();
            return u;
        });
        emailCodes.Consume(r.Email);
        return await IssueAsync(user, ip);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest r, string? ip)
    {
        var user = await users.FindByEmailAsync(r.Email.Trim());
        const string bad = "E-posta veya şifre hatalı.";
        if (user == null) throw BusinessException.Unauthorized(bad);
        if (await users.IsLockedOutAsync(user)) throw new BusinessException(423, "Çok fazla hatalı deneme. Lütfen daha sonra tekrar deneyin.");
        if (!await users.CheckPasswordAsync(user, r.Password))
        {
            await users.AccessFailedAsync(user);
            throw BusinessException.Unauthorized(bad);
        }
        if (!user.IsActive) throw BusinessException.Forbidden("Hesabınız devre dışı bırakılmış.");
        await users.ResetAccessFailedCountAsync(user);
        return await IssueAsync(user, ip);
    }

    public async Task<AuthResult> RefreshAsync(string? rawToken, string? ip)
    {
        if (string.IsNullOrEmpty(rawToken)) throw BusinessException.Unauthorized("Oturum bulunamadı.");
        var hash = TokenService.Hash(rawToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash)
            ?? throw BusinessException.Unauthorized("Oturum geçersiz.");

        if (token.RevokedAt != null)
        {
            // İptal edilmiş token tekrar kullanıldı: çalıntı olabilir, kullanıcının tüm oturumlarını kapat.
            var active = await db.RefreshTokens.Where(t => t.UserId == token.UserId && t.RevokedAt == null).ToListAsync();
            foreach (var t in active) { t.RevokedAt = DateTime.UtcNow; t.RevokedReason = "ReuseDetected"; }
            await db.SaveChangesAsync();
            throw BusinessException.Unauthorized("Oturum geçersiz.");
        }
        if (token.ExpiresAt <= DateTime.UtcNow) throw BusinessException.Unauthorized("Oturum süresi doldu.");

        var user = await users.FindByIdAsync(token.UserId.ToString());
        if (user == null || !user.IsActive) throw BusinessException.Unauthorized("Oturum geçersiz.");

        var (raw, fresh) = tokens.CreateRefreshToken(user.Id, ip);
        db.RefreshTokens.Add(fresh);
        await db.SaveChangesAsync();
        token.RevokedAt = DateTime.UtcNow;
        token.RevokedReason = "Rotated";
        token.ReplacedByTokenId = fresh.Id;
        await db.SaveChangesAsync();

        return await BuildResultAsync(user, raw, fresh.ExpiresAt);
    }

    public async Task LogoutAsync(string? rawToken)
    {
        if (string.IsNullOrEmpty(rawToken)) return;
        var hash = TokenService.Hash(rawToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.RevokedAt == null);
        if (token == null) return;
        token.RevokedAt = DateTime.UtcNow;
        token.RevokedReason = "Logout";
        await db.SaveChangesAsync();
    }

    // ===================== PROFİL =====================

    public async Task<ProfileDto> ProfileAsync(long userId)
    {
        var u = await RequireUserAsync(userId);
        return new ProfileDto(u.FullName, u.Email ?? "", u.PhoneNumber, DateTime.SpecifyKind(u.CreatedAt, DateTimeKind.Utc));
    }

    public async Task<ProfileDto> UpdateProfileAsync(long userId, UpdateProfileRequest r)
    {
        var u = await RequireUserAsync(userId);
        u.FullName = r.FullName.Trim();
        u.PhoneNumber = NormalizePhone(r.Phone);
        var res = await users.UpdateAsync(u);
        if (!res.Succeeded) throw BusinessException.BadRequest(string.Join(" ", res.Errors.Select(e => e.Description)));
        return await ProfileAsync(userId);
    }

    /// <summary>Türkiye cep/sabit hat: 10-12 hane. Boşsa null.</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var d = new string(phone.Where(char.IsDigit).ToArray());
        if (d.Length is < 10 or > 12) throw BusinessException.BadRequest("Geçerli bir telefon numarası girin (ör. 05xx xxx xx xx).");
        return phone.Trim();
    }

    /// <summary>
    /// Mevcut şifre doğrulanır (hatalı denemeler kilitlenmeye sayılır), yeni şifre Identity kurallarından geçer.
    /// Değişiklikten sonra TÜM oturumlar kapatılır; bu cihaz için yeni oturum açılır.
    /// </summary>
    public async Task<AuthResult> ChangePasswordAsync(long userId, ChangePasswordRequest r, string? ip)
    {
        var u = await RequireUserAsync(userId);
        await CheckCurrentPasswordAsync(u, r.CurrentPassword);
        if (r.CurrentPassword == r.NewPassword) throw BusinessException.BadRequest("Yeni şifre mevcut şifrenizle aynı olamaz.");
        var res = await users.ChangePasswordAsync(u, r.CurrentPassword, r.NewPassword);
        if (!res.Succeeded) throw BusinessException.BadRequest(string.Join(" ", res.Errors.Select(e => e.Description)));
        await RevokeAllAsync(u.Id, "PasswordChanged");
        return await IssueAsync(u, ip);
    }

    /// <summary>E-posta değişikliği 1. adım: şifre doğrulanır, YENİ adrese kod gönderilir.</summary>
    public async Task SendEmailChangeCodeAsync(long userId, ChangeEmailCodeRequest r)
    {
        var u = await RequireUserAsync(userId);
        await CheckCurrentPasswordAsync(u, r.CurrentPassword);
        if (string.Equals(u.Email, r.NewEmail.Trim(), StringComparison.OrdinalIgnoreCase))
            throw BusinessException.BadRequest("Yeni e-posta mevcut adresinizle aynı.");
        await emailCodes.SendCodeAsync(r.NewEmail, EmailVerificationService.PurposeChangeEmail); // adres kullanımdaysa 409
    }

    /// <summary>E-posta değişikliği 2. adım: yeni adrese giden kod doğrulanır; tüm oturumlar kapatılır, yeni oturum açılır.</summary>
    public async Task<AuthResult> ConfirmEmailChangeAsync(long userId, ConfirmEmailChangeRequest r, string? ip)
    {
        var u = await RequireUserAsync(userId);
        var email = r.NewEmail.Trim();
        emailCodes.Verify(email, r.Code, consume: false, EmailVerificationService.PurposeChangeEmail);
        if (await users.FindByEmailAsync(email) is { } other && other.Id != u.Id)
            throw BusinessException.Conflict("Bu e-posta adresiyle kayıtlı bir hesap zaten var.");

        var old = u.Email;
        u.Email = email;
        u.UserName = email;
        u.EmailConfirmed = true;
        var res = await users.UpdateAsync(u); // normalize alanları ve güvenlik damgası güncellenir
        if (!res.Succeeded) throw BusinessException.BadRequest(string.Join(" ", res.Errors.Select(e => e.Description)));
        await users.UpdateSecurityStampAsync(u);
        emailCodes.Consume(email, EmailVerificationService.PurposeChangeEmail);

        db.Notifications.Add(new Notification
        {
            UserId = u.Id, Title = "E-posta adresiniz değiştirildi",
            Message = $"Hesabınızın e-posta adresi {old} → {email} olarak değiştirildi. Bu işlemi siz yapmadıysanız hemen şifrenizi değiştirin."
        });
        await RevokeAllAsync(u.Id, "EmailChanged");
        return await IssueAsync(u, ip);
    }

    private async Task<User> RequireUserAsync(long userId) =>
        await users.FindByIdAsync(userId.ToString()) ?? throw BusinessException.Unauthorized("Kullanıcı bulunamadı.");

    private async Task CheckCurrentPasswordAsync(User u, string password)
    {
        if (await users.IsLockedOutAsync(u)) throw new BusinessException(423, "Çok fazla hatalı deneme. Lütfen daha sonra tekrar deneyin.");
        if (!await users.CheckPasswordAsync(u, password))
        {
            await users.AccessFailedAsync(u);
            throw BusinessException.BadRequest("Mevcut şifreniz hatalı.");
        }
        await users.ResetAccessFailedCountAsync(u);
    }

    private async Task RevokeAllAsync(long userId, string reason)
    {
        var now = DateTime.UtcNow;
        await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, reason));
    }

    public async Task<UserDto> MeAsync(long userId)
    {
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw BusinessException.Unauthorized("Kullanıcı bulunamadı.");
        return await ToDtoAsync(user);
    }

    // ---- yardımcılar ----
    private static User NewUser(RegisterCustomerRequest r) => new()
    {
        FullName = r.FullName.Trim(),
        Email = r.Email.Trim(),
        UserName = r.Email.Trim(),
        PhoneNumber = r.Phone?.Trim(),
        EmailConfirmed = true // kayıttan önce e-posta kodu doğrulandı
    };

    private async Task CreateUserAsync(User user, string password, string role)
    {
        var res = await users.CreateAsync(user, password);
        if (!res.Succeeded) throw BusinessException.BadRequest(string.Join(" ", res.Errors.Select(e => e.Description)));
        var roleRes = await users.AddToRoleAsync(user, role);
        if (!roleRes.Succeeded) throw new InvalidOperationException("Rol atanamadı: " + string.Join(",", roleRes.Errors.Select(e => e.Description)));
    }

    private async Task<AuthResult> IssueAsync(User user, string? ip)
    {
        var (raw, entity) = tokens.CreateRefreshToken(user.Id, ip);
        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync();
        return await BuildResultAsync(user, raw, entity.ExpiresAt);
    }

    private async Task<AuthResult> BuildResultAsync(User user, string rawRefresh, DateTime refreshExpires)
    {
        var dto = await ToDtoAsync(user);
        var access = tokens.CreateAccessToken(user, dto.Roles);
        return new AuthResult(new AuthResponse(access, tokens.AccessSeconds, dto), rawRefresh, refreshExpires);
    }

    private async Task<UserDto> ToDtoAsync(User user)
    {
        var roles = (await users.GetRolesAsync(user)).ToArray();
        string? marketStatus = null;
        if (roles.Contains(RoleNames.MarketOwner))
            marketStatus = (await db.Markets.AsNoTracking().Where(m => m.OwnerUserId == user.Id)
                .Select(m => (MarketStatus?)m.Status).FirstOrDefaultAsync())?.ToString();
        return new UserDto(user.Id, user.FullName, user.Email ?? "", roles, marketStatus);
    }
}

public record AuthResult(AuthResponse Response, string RefreshToken, DateTime RefreshExpiresAt);
