namespace ISL.Application.Profile;

public enum ChangePasswordError
{
    None,
    UserNotFound,
    PasswordsDoNotMatch,
    SamePassword,
    WrongCurrentPassword,
    WeakPassword
}

public class ChangePasswordResult
{
    public ChangePasswordError Error { get; private init; }
    public IReadOnlyList<string> Errors { get; private init; } = [];

    public static ChangePasswordResult Ok() => new() { Error = ChangePasswordError.None };

    public static ChangePasswordResult Fail(ChangePasswordError error, IReadOnlyList<string>? errors = null) =>
        new() { Error = error, Errors = errors ?? [] };
}