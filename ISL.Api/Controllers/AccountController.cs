using ISL.Application.Profile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me")]
[Authorize]
public class AccountController : ControllerBase
{
    private readonly IAccountService _accountService;

    public AccountController(IAccountService accountService)
    {
        _accountService = accountService;
    }

    [HttpPost("delete")]
    public async Task<IActionResult> Delete(DeleteAccountRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _accountService.DeleteAsync(userId, request, ct);

        return result.Error switch
        {
            DeleteAccountError.None => NoContent(),
            DeleteAccountError.NotFound => NotFound(),
            DeleteAccountError.Conflict => Conflict(new { errors = new[] { result.Message } }),
            _ => BadRequest(new { errors = new[] { result.Message } })
        };
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}