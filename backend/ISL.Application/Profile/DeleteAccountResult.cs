namespace ISL.Application.Profile;

public enum DeleteAccountError
{
    None,
    NotFound,
    ValidationFailed,
    Conflict
}

public record DeleteAccountResult(DeleteAccountError Error, string? Message = null)
{
    public static DeleteAccountResult Ok() => new(DeleteAccountError.None);

    public static DeleteAccountResult Fail(DeleteAccountError error, string? message = null) => new(error, message);
}