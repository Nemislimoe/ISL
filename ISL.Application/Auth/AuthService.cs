using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ISL.Application.Auth;

public class AuthService(
    UserManager<User> userManager,
    IAppDbContext db,
    IEmailSender emailSender,
    ITokenService tokenService,
    IOptions<JwtOptions> jwtOptions) : IAuthService
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(60);
    private const int MaxFailedAttempts = 5;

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

        await userManager.AddToRoleAsync(user, "User");

        await SendNewCodeAsync(user, ct);

        return AuthResult.Success(user.Id);
    }

    public async Task<AuthResult> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken ct = default)
    {
        const string invalid = "Невірний або прострочений код.";

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Code))
            return AuthResult.Failure(invalid);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return AuthResult.Failure(invalid);

        if (user.EmailConfirmed)
            return AuthResult.Failure("Email уже підтверджено.");

        var now = DateTime.UtcNow;
        var code = await db.EmailVerificationCodes
            .Where(c => c.UserId == user.Id && !c.IsUsed && c.ExpiresAt > now)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (code is null || code.FailedAttempts >= MaxFailedAttempts)
            return AuthResult.Failure(invalid);

        if (!VerificationCodeHelper.Verify(user.Id, request.Code.Trim(), code.CodeHash))
        {
            code.FailedAttempts++;
            await db.SaveChangesAsync(ct);
            return AuthResult.Failure(invalid);
        }

        code.IsUsed = true;
        await db.SaveChangesAsync(ct);

        user.EmailConfirmed = true;
        var update = await userManager.UpdateAsync(user);
        if (!update.Succeeded)
            return AuthResult.Failure(update.Errors.Select(e => e.Description).ToArray());

        return AuthResult.Success(user.Id);
    }

    public async Task<AuthResult> ResendCodeAsync(ResendCodeRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
            return AuthResult.Failure("Вкажіть email.");

        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        // Не розкриваємо, чи існує такий email: для неіснуючого або вже підтвердженого
        // повертаємо той самий успіх, але нічого не надсилаємо.
        if (user is null || user.EmailConfirmed)
            return AuthResult.Success(user?.Id ?? Guid.Empty);

        var last = await db.EmailVerificationCodes
            .Where(c => c.UserId == user.Id)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (last is not null && DateTime.UtcNow - last.CreatedAt < ResendInterval)
            return AuthResult.Failure("Зачекайте хвилину перед повторним надсиланням коду.");

        await SendNewCodeAsync(user, ct);
        return AuthResult.Success(user.Id);
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        const string invalid = "Невірний логін або пароль.";

        if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrWhiteSpace(request.Password))
            return LoginResult.Failure(invalid);

        var login = request.Login.Trim();
        User? user;
        if (login.Contains('@'))
        {
            user = await userManager.FindByEmailAsync(login);
        }
        else
        {
            var phone = PhoneNormalizer.Normalize(login);
            user = phone is null
                ? null
                : await db.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone, ct);
        }

        if (user is null)
            return LoginResult.Failure(invalid);

        if (await userManager.IsLockedOutAsync(user))
            return LoginResult.Failure("Забагато невдалих спроб. Спробуйте пізніше.");

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user);
            return LoginResult.Failure(invalid);
        }

        if (!user.EmailConfirmed)
            return LoginResult.Failure("Підтвердіть email перед входом.");

        await userManager.ResetAccessFailedCountAsync(user);

        var roles = await userManager.GetRolesAsync(user);
        var accessToken = tokenService.CreateAccessToken(user, roles);

        var refreshToken = RefreshTokenHelper.Generate();
        var lifetimeDays = request.RememberMe ? jwtOptions.Value.RefreshTokenDays : 1;
        var now = DateTime.UtcNow;

        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = RefreshTokenHelper.Hash(refreshToken),
            CreatedAt = now,
            ExpiresAt = now.AddDays(lifetimeDays)
        });
        await db.SaveChangesAsync(ct);

        return LoginResult.Success(accessToken, refreshToken);
    }

        public async Task<LoginResult> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        const string invalid = "Недійсний refresh-токен.";

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return LoginResult.Failure(invalid);

        var hash = RefreshTokenHelper.Hash(request.RefreshToken.Trim());
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null)
            return LoginResult.Failure(invalid);

        var now = DateTime.UtcNow;

        // Повторне використання вже погашеного токена: відкликаємо всі активні токени користувача.
        if (stored.RevokedAt is not null)
        {
            var active = await db.RefreshTokens
                .Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                .ToListAsync(ct);

            foreach (var t in active)
                t.RevokedAt = now;

            await db.SaveChangesAsync(ct);
            return LoginResult.Failure(invalid);
        }

        if (stored.ExpiresAt <= now)
            return LoginResult.Failure(invalid);

        var user = await userManager.FindByIdAsync(stored.UserId.ToString());
        if (user is null)
            return LoginResult.Failure(invalid);

        var roles = await userManager.GetRolesAsync(user);
        var accessToken = tokenService.CreateAccessToken(user, roles);

        var newRefresh = RefreshTokenHelper.Generate();
        var newEntity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = RefreshTokenHelper.Hash(newRefresh),
            CreatedAt = now,
            // той самий строк життя, що й у старого токена
            ExpiresAt = now + (stored.ExpiresAt - stored.CreatedAt)
        };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // умова в самому UPDATE: паралельний запит міг щойно погасити цей токен
        var revoked = await db.RefreshTokens
            .Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByTokenId, newEntity.Id), ct);

        if (revoked == 0)
            return LoginResult.Failure(invalid);

        db.RefreshTokens.Add(newEntity);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return LoginResult.Success(accessToken, newRefresh);
    }

    public async Task<AuthResult> LogoutAsync(RefreshRequest request, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var hash = RefreshTokenHelper.Hash(request.RefreshToken.Trim());
            var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

            if (stored is not null && stored.RevokedAt is null)
            {
                stored.RevokedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }

        return AuthResult.Success(Guid.Empty);
    }

    private async Task SendNewCodeAsync(User user, CancellationToken ct)
    {
        // попередні коди стають недійсними
        var oldCodes = await db.EmailVerificationCodes
            .Where(c => c.UserId == user.Id && !c.IsUsed)
            .ToListAsync(ct);
        foreach (var old in oldCodes)
            old.IsUsed = true;

        var plainCode = VerificationCodeHelper.Generate();
        var now = DateTime.UtcNow;

        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            CodeHash = VerificationCodeHelper.Hash(user.Id, plainCode),
            CreatedAt = now,
            ExpiresAt = now + CodeLifetime
        });
        await db.SaveChangesAsync(ct);

        await emailSender.SendAsync(
            user.Email!,
            "Код підтвердження ISL",
            $"Ваш код підтвердження: {plainCode}. Він діє 10 хвилин.",
            ct);
    }
}