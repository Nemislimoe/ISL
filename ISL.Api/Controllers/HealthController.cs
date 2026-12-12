using ISL.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

public record HealthResponse(string Status, string Database);

[ApiController]
[Route("api/[controller]")]
public class HealthController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var canConnect = await db.Database.CanConnectAsync(ct);

        return canConnect
            ? Ok(new HealthResponse("ok", "connected"))
            : StatusCode(StatusCodes.Status503ServiceUnavailable, new HealthResponse("error", "unreachable"));
    }
}