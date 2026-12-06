using ISL.Application.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/listings")]
public class ListingsController : ControllerBase
{
    private readonly IListingService _listingService;
    private readonly ICatalogService _catalogService;

    public ListingsController(IListingService listingService, ICatalogService catalogService)
    {
        _listingService = listingService;
        _catalogService = catalogService;
    }

    [HttpGet]
    public async Task<ActionResult<CatalogPageDto>> Search([FromQuery] CatalogQuery query, CancellationToken ct)
    {
        return Ok(await _catalogService.SearchAsync(query, GetOptionalUserId(), ct));
    }

    [HttpGet("category-counts")]
    public async Task<ActionResult<IReadOnlyList<CategoryCountDto>>> GetCategoryCounts(
        [FromQuery] string? search, CancellationToken ct)
    {
        return Ok(await _catalogService.GetCategoryCountsAsync(search, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PublicListingDto>> Get(Guid id, CancellationToken ct)
    {
        var listing = await _catalogService.GetAsync(id, GetOptionalUserId(), ct);

        return listing is null ? NotFound() : Ok(listing);
    }

    [HttpGet("{id:guid}/similar")]
    public async Task<ActionResult<IReadOnlyList<CatalogItemDto>>> GetSimilar(Guid id, CancellationToken ct)
    {
        var items = await _catalogService.GetSimilarAsync(id, GetOptionalUserId(), ct);

        return items is null ? NotFound() : Ok(items);
    }

    [HttpGet("{id:guid}/phone")]
    [Authorize]
    public async Task<IActionResult> GetPhone(Guid id, CancellationToken ct)
    {
        var phone = await _listingService.GetPhoneAsync(id, ct);

        return string.IsNullOrEmpty(phone) ? NotFound() : Ok(new { phone });
    }

    private Guid? GetOptionalUserId()
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out var userId) ? userId : null;
    }
}