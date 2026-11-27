using System.Security.Claims;
using MarketGo.API.DTOs;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MarketGo.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, EmailVerificationService emailCodes) : ControllerBase
{
    private const string Cookie = "mg_rt";

    [HttpPost("email-code/send"), EnableRateLimiting("auth")]
    public async Task<IActionResult> SendEmailCode(SendEmailCodeRequest r)
    {
        await emailCodes.SendCodeAsync(r.Email);
        return NoContent();
    }

    [HttpPost("email-code/verify"), EnableRateLimiting("auth")]
    public IActionResult VerifyEmailCode(VerifyEmailCodeRequest r)
    {
        emailCodes.Verify(r.Email, r.Code, consume: false);
        return NoContent();
    }

    [HttpPost("register-customer"), EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> RegisterCustomer(RegisterCustomerRequest r)
        => Respond(await auth.RegisterCustomerAsync(r, Ip()));

    [HttpPost("register-owner"), EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> RegisterOwner(RegisterOwnerRequest r)
        => Respond(await auth.RegisterOwnerAsync(r, Ip()));

    [HttpPost("login"), EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest r)
        => Respond(await auth.LoginAsync(r, Ip()));

    [HttpPost("refresh"), EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Refresh()
        => Respond(await auth.RefreshAsync(Request.Cookies[Cookie], Ip()));

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await auth.LogoutAsync(Request.Cookies[Cookie]);
        Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/api/auth" });
        return NoContent();
    }

    // Şifre / e-posta değişikliği burada: yeni oturumun refresh cookie'si (Path=/api/auth) bu yanıtla yazılır.
    [Authorize, HttpPost("change-password"), EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> ChangePassword(ChangePasswordRequest r)
        => Respond(await auth.ChangePasswordAsync(UserIdClaim(), r, Ip()));

    [Authorize, HttpPost("change-email/send-code"), EnableRateLimiting("auth")]
    public async Task<IActionResult> SendEmailChangeCode(ChangeEmailCodeRequest r)
    {
        await auth.SendEmailChangeCodeAsync(UserIdClaim(), r);
        return NoContent();
    }

    [Authorize, HttpPost("change-email/confirm"), EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> ConfirmEmailChange(ConfirmEmailChangeRequest r)
        => Respond(await auth.ConfirmEmailChangeAsync(UserIdClaim(), r, Ip()));

    private long UserIdClaim() => long.Parse(User.FindFirstValue("sub")!);

    [Authorize, HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me()
        => await auth.MeAsync(long.Parse(User.FindFirstValue("sub")!));

    private ActionResult<AuthResponse> Respond(AuthResult r)
    {
        Response.Cookies.Append(Cookie, r.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,          // geliştirmede http://localhost için false, https'te true
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth",                // yalnızca auth uç noktalarına gönderilir
            Expires = r.RefreshExpiresAt
        });
        return r.Response;
    }

    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
