using ISL.Application.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] OrderTab tab = OrderTab.All,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        return Ok(await _orderService.GetMineListAsync(userId, tab, search, page, pageSize, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var order = await _orderService.GetMineAsync(userId, id, ct);

        return order is null ? NotFound() : Ok(order);
    }
    
    [HttpPost("checkout")]
    public async Task<IActionResult> Checkout(CheckoutRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _orderService.CheckoutAsync(userId, request, ct);

        return result.Error switch
        {
            OrderError.None => StatusCode(StatusCodes.Status201Created, result.Orders),
            OrderError.NotFound => NotFound(),
            OrderError.Conflict => Conflict(new { errors = result.Errors ?? new List<string>() }),
            _ => BadRequest(new { errors = result.Errors ?? new List<string>() })
        };
    }

    [HttpPost("{id:guid}/pay")]
    public async Task<IActionResult> Pay(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _orderService.PayAsync(userId, id, ct);

        return result.Error switch
        {
            OrderError.None => Ok(result.Order),
            OrderError.NotFound => NotFound(),
            _ => Conflict(new { errors = result.Errors ?? new List<string>() })
        };
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
    
    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancelOrderRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _orderService.CancelAsync(userId, id, request, ct);

        return result.Error switch
        {
            OrderError.None => Ok(result.Order),
            OrderError.NotFound => NotFound(),
            OrderError.Conflict => Conflict(new { errors = result.Errors ?? new List<string>() }),
            _ => BadRequest(new { errors = result.Errors ?? new List<string>() })
        };
    }
    
    [HttpPost("{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _orderService.ConfirmAsync(userId, id, ct);

        return result.Error switch
        {
            OrderError.None => Ok(result.Order),
            OrderError.NotFound => NotFound(),
            _ => Conflict(new { errors = result.Errors ?? new List<string>() })
        };
    }
}