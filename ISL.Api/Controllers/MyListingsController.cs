using ISL.Application.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me/listings")]
[Authorize]
public class MyListingsController : ControllerBase
{
    private readonly IListingService _listingService;

    public MyListingsController(IListingService listingService)
    {
        _listingService = listingService;
    }

    [HttpPost]
    public async Task<IActionResult> Create(SaveListingRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.CreateDraftAsync(userId, request, ct);

        return result.Error switch
        {
            ListingError.None => CreatedAtAction(nameof(Get), new { id = result.Listing!.Id }, result.Listing),
            ListingError.CategoryNotFound => BadRequest(new { errors = new[] { "Категорію не знайдено." } }),
            ListingError.CategoryNotLeaf => BadRequest(new { errors = new[] { "Оберіть підкатегорію." } }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var listing = await _listingService.GetMineAsync(userId, id, ct);

        return listing is null ? NotFound() : Ok(listing);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}