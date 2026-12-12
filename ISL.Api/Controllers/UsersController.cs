using ISL.Application.Listings;
using ISL.Application.Profile;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/users")]
public class UsersController(IProfileService profileService, ICatalogService catalogService) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [ProducesResponseType<PublicProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublic(Guid id, CancellationToken ct)
    {
        var profile = await profileService.GetPublicAsync(id, ct);

        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpGet("{id:guid}/listings")]
    [ProducesResponseType<CatalogPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CatalogPageDto>> GetListings(
        Guid id, [FromQuery] CatalogQuery query, CancellationToken ct)
    {
        var page = await catalogService.GetByUserAsync(id, query, GetOptionalUserId(), ct);

        return page is null ? NotFound() : Ok(page);
    }

    private Guid? GetOptionalUserId()
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out var userId) ? userId : null;
    }
}