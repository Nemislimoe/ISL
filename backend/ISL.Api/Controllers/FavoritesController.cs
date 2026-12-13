using ISL.Application.Favorites;
using ISL.Application.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me/favorites")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class FavoritesController : ControllerBase
{
    private readonly IFavoriteService _favoriteService;

    public FavoritesController(IFavoriteService favoriteService)
    {
        _favoriteService = favoriteService;
    }

    [HttpGet]
    [ProducesResponseType<CatalogPageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        CatalogPageDto result = await _favoriteService.GetMineAsync(userId, page, pageSize, ct);

        return Ok(result);
    }

    [HttpPut("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Add(Guid listingId, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var error = await _favoriteService.AddAsync(userId, listingId, ct);

        return error switch
        {
            FavoriteError.None => NoContent(),
            FavoriteError.NotFound => NotFound(),
            _ => BadRequest(new { errors = new[] { "Не можна додати власне оголошення в обране." } })
        };
    }

    [HttpDelete("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid listingId, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        await _favoriteService.RemoveAsync(userId, listingId, ct);

        return NoContent();
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}