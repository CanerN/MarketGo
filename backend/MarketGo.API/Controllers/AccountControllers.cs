using System.Security.Claims;
using MarketGo.API.Common;
using MarketGo.API.Data;
using MarketGo.API.DTOs;
using MarketGo.API.Entities;
using MarketGo.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MarketGo.API.Controllers;

/// <summary>/api/me/* : giriş yapan kullanıcının profil bilgileri.</summary>
[ApiController]
[Authorize]
[Route("api/me")]
public class ProfileController(AuthService auth) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);

    [HttpGet("profile")]
    public Task<ProfileDto> Get() => auth.ProfileAsync(UserId);

    [HttpPut("profile")]
    public Task<ProfileDto> Update(UpdateProfileRequest r) => auth.UpdateProfileAsync(UserId, r);
}

/// <summary>/api/me/addresses : müşterinin kayıtlı teslimat adresleri (en fazla 5). Yalnızca kendi adresleri.</summary>
[ApiController]
[Authorize(Roles = RoleNames.Customer)]
[Route("api/me/addresses")]
public class AddressesController(AddressService addresses) : ControllerBase
{
    private long UserId => long.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public Task<List<AddressDto>> List() => addresses.ListAsync(UserId);

    [HttpPost]
    public async Task<ActionResult<AddressDto>> Create(AddressRequest r) => StatusCode(201, await addresses.CreateAsync(UserId, r));

    [HttpPut("{id:long}")]
    public Task<AddressDto> Update(long id, AddressRequest r) => addresses.UpdateAsync(UserId, id, r);

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id) { await addresses.DeleteAsync(UserId, id); return NoContent(); }

    [HttpPost("{id:long}/default")]
    public Task<AddressDto> SetDefault(long id) => addresses.SetDefaultAsync(UserId, id);
}

/// <summary>Konum → adres (ters geocoding). Yalnızca giriş yapmış kullanıcılar, hız sınırlı.</summary>
[ApiController]
[Authorize]
[Route("api/geo")]
public class GeoController(GeoService geo) : ControllerBase
{
    [HttpGet("reverse"), EnableRateLimiting("geo")]
    public Task<ReverseGeocodeDto> Reverse([FromQuery] double lat, [FromQuery] double lng) => geo.ReverseAsync(lat, lng);
}

/// <summary>Sepette seçilen adresin marketin teslimat bölgesinde olup olmadığı.</summary>
[ApiController]
[Authorize(Roles = RoleNames.Customer)]
[Route("api/shop/markets/{marketId:long}/delivery-check")]
public class DeliveryCheckController(AppDbContext db, AddressService addresses) : ControllerBase
{
    [HttpGet]
    public async Task<DeliveryCheckDto> Check(long marketId, [FromQuery] long addressId)
    {
        var market = await db.Markets.AsNoTracking().FirstOrDefaultAsync(m => m.Id == marketId && m.Status == MarketStatus.Approved)
            ?? throw BusinessException.NotFound("Market bulunamadı.");
        var addr = await addresses.GetOwnedAsync(long.Parse(User.FindFirstValue("sub")!), addressId);
        return AddressService.CheckDelivery(market, addr);
    }
}
