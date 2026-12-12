using ISL.Application.Orders;
using ISL.Application.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me/sales")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class SalesController : ControllerBase
{
    private readonly ISalesService _salesService;

    public SalesController(ISalesService salesService)
    {
        _salesService = salesService;
    }

    [HttpGet]
    [ProducesResponseType<SalesPageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] OrderTab tab = OrderTab.All,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        return Ok(await _salesService.GetListAsync(userId, tab, search, page, pageSize, ct));
    }

    [HttpGet("stats")]
    [ProducesResponseType<SalesStatsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stats(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        return Ok(await _salesService.GetStatsAsync(userId, ct));
    }
    
    [HttpGet("{id:guid}")]
    [ProducesResponseType<SaleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var sale = await _salesService.GetAsync(userId, id, ct);

        return sale is null ? NotFound() : Ok(sale);
    }

    [HttpPost("{id:guid}/ship")]
    [ProducesResponseType<SaleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Ship(Guid id, [FromBody] ShipRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _salesService.ShipAsync(userId, id, request.TrackingNumber, ct);

        return result.Error switch
        {
            null => Ok(result.Sale),
            SaleError.NotFound => NotFound(),
            SaleError.ValidationFailed => BadRequest(new { errors = new[] { result.Message } }),
            _ => Conflict(new { errors = new[] { result.Message } })
        };
    }
    
    [HttpPost("{id:guid}/in-transit")]
    [ProducesResponseType<SaleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> InTransit(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _salesService.MarkInTransitAsync(userId, id, ct);

        return result.Error switch
        {
            null => Ok(result.Sale),
            SaleError.NotFound => NotFound(),
            _ => Conflict(new { errors = new[] { result.Message } })
        };
    }
    
    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}