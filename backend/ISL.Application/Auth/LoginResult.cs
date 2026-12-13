namespace ISL.Application.Auth;

public record LoginResult(
    bool Succeeded,
    string? AccessToken,
    string? RefreshToken,
    IReadOnlyList<string> Errors)
{
    public static LoginResult Success(string accessToken, string refreshToken) =>
        new(true, accessToken, refreshToken, Array.Empty<string>());

    public static LoginResult Failure(params string[] errors) =>
        new(false, null, null, errors);
}