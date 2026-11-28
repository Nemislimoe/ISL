using ISL.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace ISL.Application.Auth;

public class AuthService(UserManager<User> userManager) : IAuthService
{
    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.FirstName))
            errors.Add("Вкажіть ім'я.");
        if (string.IsNullOrWhiteSpace(request.LastName))
            errors.Add("Вкажіть прізвище.");
        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
            errors.Add("Вкажіть коректний email.");
        if (request.Password != request.ConfirmPassword)
            errors.Add("Паролі не збігаються.");
        if (!request.AcceptTerms)
            errors.Add("Потрібно прийняти умови користування.");

        var phone = PhoneNormalizer.Normalize(request.Phone);
        if (phone is null)
            errors.Add("Вкажіть коректний український номер телефону.");

        if (errors.Count > 0)
            return AuthResult.Failure(errors.ToArray());

        var email = request.Email.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
            return AuthResult.Failure("Користувач з таким email уже існує.");

        if (userManager.Users.Any(u => u.PhoneNumber == phone))
            return AuthResult.Failure("Користувач з таким телефоном уже існує.");

        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            PhoneNumber = phone,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim()
        };

        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            return AuthResult.Failure(result.Errors.Select(e => e.Description).ToArray());

        return AuthResult.Success(user.Id);
    }
}