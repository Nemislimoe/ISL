namespace ISL.Application.Auth;

public record LoginRequest(string Login, string Password, bool RememberMe);