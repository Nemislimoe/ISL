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

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out userId);
}