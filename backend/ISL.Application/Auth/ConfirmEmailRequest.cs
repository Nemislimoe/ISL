namespace ISL.Application.Auth;

public record ConfirmEmailRequest(string Email, string Code);