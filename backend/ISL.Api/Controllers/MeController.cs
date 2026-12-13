using ISL.Application.Profile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class MeController : ControllerBase
{
    private const long MaxAvatarBytes = 5 * 1024 * 1024;

    private readonly IProfileService _profileService;

    public MeController(IProfileService profileService)
    {
        _profileService = profileService;
    }

    [HttpGet]
    [ProducesResponseType<ProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var profile = await _profileService.GetAsync(userId, ct);

        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPut]
    [ProducesResponseType<ProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(UpdateProfileRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var profile = await _profileService.UpdateAsync(userId, request, ct);

        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPost("avatar")]
    [ProducesResponseType<ProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [RequestSizeLimit(MaxAvatarBytes + 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile? file, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new { errors = new[] { "Файл не передано." } });

        await using var stream = file.OpenReadStream();
        var result = await _profileService.SetAvatarAsync(userId, stream, file.Length, ct);

        return result.Error switch
        {
            AvatarError.None => Ok(result.Profile),
            AvatarError.UserNotFound => NotFound(),
            AvatarError.TooLarge => StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { errors = new[] { "Файл завеликий. Максимум 5 МБ." } }),
            _ => BadRequest(new { errors = new[] { "Непідтримуваний формат. Дозволені JPEG, PNG, WebP." } })
        };
    }

    [HttpDelete("avatar")]
    [ProducesResponseType<ProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAvatar(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var profile = await _profileService.RemoveAvatarAsync(userId, ct);

        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _profileService.ChangePasswordAsync(userId, request, ct);

        return result.Error switch
        {
            ChangePasswordError.None => NoContent(),
            ChangePasswordError.UserNotFound => NotFound(),
            ChangePasswordError.PasswordsDoNotMatch => BadRequest(new { errors = new[] { "Паролі не збігаються." } }),
            ChangePasswordError.SamePassword => BadRequest(new { errors = new[] { "Новий пароль має відрізнятися від поточного." } }),
            ChangePasswordError.WrongCurrentPassword => BadRequest(new { errors = new[] { "Поточний пароль хибний." } }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }
    
    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}