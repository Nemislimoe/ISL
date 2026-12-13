using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Auth;

public record ForgotPasswordRequest(string Email);

public record ResetPasswordRequest(string Email, string Code, string NewPassword, string ConfirmNewPassword);

public class PasswordResetService(UserManager<User> userManager, IAppDbContext db, IEmailSender emailSender)
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(60);
    private const int MaxAttempts = 5;
    private const string InvalidCode = "Невірний або прострочений код.";

    // нічого не повертає: відповідь однакова, чи є такий email, чи ні
    public async Task SendCodeAsync(ForgotPasswordRequest request, CancellationToken ct = default)
    {
        var user = await FindUserAsync(request.Email);
        if (user is null)
            return;

        var now = DateTime.UtcNow;

        if (await db.PasswordResetCodes.AnyAsync(c => c.UserId == user.Id && c.CreatedAt > now - ResendInterval, ct))
            return;

        // діє лише останній код
        await db.PasswordResetCodes
            .Where(c => c.UserId == user.Id && !c.IsUsed)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsUsed, true), ct);

        var code = VerificationCodeHelper.Generate();

        db.PasswordResetCodes.Add(new PasswordResetCode
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            CodeHash = VerificationCodeHelper.Hash(user.Id, code),
            CreatedAt = now,
            ExpiresAt = now + CodeLifetime
        });
        await db.SaveChangesAsync(ct);

        await emailSender.SendAsync(
            user.Email!,
            "Відновлення пароля ISL",
            $"Ваш код для зміни пароля: {code}. Він діє 10 хвилин.",
            ct);
    }

    // повертає список помилок; порожній список означає, що пароль змінено
    public async Task<List<string>> ResetAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        if (request.NewPassword != request.ConfirmNewPassword)
            return ["Паролі не збігаються."];

        var user = await FindUserAsync(request.Email);
        if (user is null)
            return [InvalidCode];

        var now = DateTime.UtcNow;

        var entry = await db.PasswordResetCodes
            .AsNoTracking()
            .Where(c => c.UserId == user.Id && !c.IsUsed)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (entry is null)
            return [InvalidCode];

        // спроба рахується одним UPDATE, щоб паралельні запити не обійшли ліміт
        var counted = await db.PasswordResetCodes
            .Where(c => c.Id == entry.Id && !c.IsUsed && c.ExpiresAt > now && c.FailedAttempts < MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.FailedAttempts, c => c.FailedAttempts + 1), ct);

        if (counted == 0 || !VerificationCodeHelper.Verify(user.Id, request.Code.Trim(), entry.CodeHash))
            return [InvalidCode];

        foreach (var validator in userManager.PasswordValidators)
        {
            var check = await validator.ValidateAsync(userManager, user, request.NewPassword);
            if (!check.Succeeded)
                return check.Errors.Select(e => e.Description).ToList();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var used = await db.PasswordResetCodes
            .Where(c => c.Id == entry.Id && !c.IsUsed)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsUsed, true), ct);
        if (used == 0)
            return [InvalidCode];

        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, request.NewPassword);
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        var updated = await userManager.UpdateSecurityStampAsync(user);
        if (!updated.Succeeded)
            return updated.Errors.Select(e => e.Description).ToList();

        // завершуємо всі сеанси
        await db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);

        await transaction.CommitAsync(ct);
        return [];
    }

    private async Task<User?> FindUserAsync(string email)
    {
        var user = await userManager.FindByEmailAsync(email.Trim());
        return user is { EmailConfirmed: true, DeletedAt: null } ? user : null;
    }
}