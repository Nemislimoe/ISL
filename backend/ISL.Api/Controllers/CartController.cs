using ISL.Application.Cart;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me/cart")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class CartController : ControllerBase
{
    private readonly ICartService _cartService;

    public CartController(ICartService cartService)
    {
        _cartService = cartService;
    }

    [HttpGet]
    [ProducesResponseType<List<CartItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        return Ok(await _cartService.GetMineAsync(userId, ct));
    }

    [HttpPut("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Add(Guid listingId, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var error = await _cartService.AddAsync(userId, listingId, ct);

        return error switch
        {
            CartError.None => NoContent(),
            CartError.NotFound => NotFound(),
            _ => BadRequest(new { errors = new[] { "Не можна додати власне оголошення в кошик." } })
        };
    }

    [HttpDelete("{listingId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid listingId, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        await _cartService.RemoveAsync(userId, listingId, ct);

        return NoContent();
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}