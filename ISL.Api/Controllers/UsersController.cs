using ISL.Application.Profile;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/users")]
public class UsersController(IProfileService profileService) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetPublic(Guid id, CancellationToken ct)
    {
        var profile = await profileService.GetPublicAsync(id, ct);

        return profile is null ? NotFound() : Ok(profile);
    }
}