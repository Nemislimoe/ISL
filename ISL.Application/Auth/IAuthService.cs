namespace ISL.Application.Auth;

public interface IAuthService
{
    Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<AuthResult> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken ct = default);
    Task<AuthResult> ResendCodeAsync(ResendCodeRequest request, CancellationToken ct = default);
    Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default);
}