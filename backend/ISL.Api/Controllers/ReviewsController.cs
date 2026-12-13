using ISL.Application.Reviews;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Authorize]
public class ReviewsController : ControllerBase
{
    private readonly IReviewService _reviews;

    public ReviewsController(IReviewService reviews)
    {
        _reviews = reviews;
    }

    [HttpPost("api/orders/{orderId:guid}/review")]
    [ProducesResponseType<ReviewDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(Guid orderId, CreateReviewRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _reviews.CreateAsync(userId, orderId, request, ct);

        return result.Error switch
        {
            ReviewError.None => StatusCode(StatusCodes.Status201Created, result.Review),
            ReviewError.NotFound => NotFound(new { errors = result.Errors }),
            ReviewError.Conflict => Conflict(new { errors = result.Errors }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }
    
    [AllowAnonymous]
    [HttpGet("api/sellers/{sellerId:guid}/reviews")]
    [ProducesResponseType<SellerReviewsPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBySeller(
        Guid sellerId, CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var result = await _reviews.GetBySellerAsync(sellerId, page, pageSize, ct);

        return result is null
            ? NotFound(new { errors = new[] { "Продавця не знайдено." } })
            : Ok(result);
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out userId);
}