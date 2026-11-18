using ISL.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HealthController(AppDbContext db) : ControllerBase {

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) {
        
        var canConnect = await db.Database.CanConnectAsync(ct);

        return canConnect
            ? Ok(new { status = "ok", database = "connected" })
            : StatusCode(503, new { status = "error", database = "unreachable" });
    }
}