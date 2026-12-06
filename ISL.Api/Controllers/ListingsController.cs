using ISL.Application.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/listings")]
public class ListingsController : ControllerBase
{
    private readonly IListingService _listingService;

    public ListingsController(IListingService listingService)
    {
        _listingService = listingService;
    }

    [HttpGet("{id:guid}/phone")]
    [Authorize]
    public async Task<IActionResult> GetPhone(Guid id, CancellationToken ct)
    {
        var phone = await _listingService.GetPhoneAsync(id, ct);

        return string.IsNullOrEmpty(phone) ? NotFound() : Ok(new { phone });
    }
}