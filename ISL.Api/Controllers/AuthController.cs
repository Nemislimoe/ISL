using ISL.Application.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ISL.Api.Controllers;

public record UserIdResponse(Guid UserId);

public record TokensResponse(string AccessToken, string RefreshToken);

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
public class AuthController(IAuthService authService) : ControllerBase
{
    [HttpPost("register")]
    [ProducesResponseType<UserIdResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var result = await authService.RegisterAsync(request, ct);

        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors });

        return Ok(new UserIdResponse(result.UserId!.Value));
    }

    [HttpPost("confirm-email")]
    [ProducesResponseType<UserIdResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request, CancellationToken ct)
    {
        var result = await authService.ConfirmEmailAsync(request, ct);

        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors });

        return Ok(new UserIdResponse(result.UserId!.Value));
    }

    [HttpPost("resend-code")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResendCode(ResendCodeRequest request, CancellationToken ct)
    {
        var result = await authService.ResendCodeAsync(request, ct);

        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors });

        return Ok();
    }

    [HttpPost("login")]
    [ProducesResponseType<TokensResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);

        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors });

        return Ok(new TokensResponse(result.AccessToken!, result.RefreshToken!));
    }

    [HttpPost("refresh")]
    [ProducesResponseType<TokensResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshRequest request, CancellationToken ct)
    {
        var result = await authService.RefreshAsync(request, ct);

        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors });

        return Ok(new TokensResponse(result.AccessToken!, result.RefreshToken!));
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await authService.LogoutAsync(request, ct);
        return Ok();
    }
}