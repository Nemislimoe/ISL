namespace ISL.Application.Auth;

public record AuthResult(bool Succeeded, Guid? UserId, IReadOnlyList<string> Errors)
{
    public static AuthResult Success(Guid userId) =>
        new(true, userId, Array.Empty<string>());

    public static AuthResult Failure(params string[] errors) =>
        new(false, null, errors);
}