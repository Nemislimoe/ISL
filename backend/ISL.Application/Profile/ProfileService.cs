using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ISL.Application.Reviews;

namespace ISL.Application.Profile;

public class ProfileService : IProfileService
{
    private const long MaxAvatarBytes = 5 * 1024 * 1024;
    private const string AvatarFolder = "avatars";

    private readonly IAppDbContext _db;
    private readonly IFileStorage _storage;
    private readonly UserManager<User> _userManager;

    public ProfileService(IAppDbContext db, IFileStorage storage, UserManager<User> userManager)
    {
        _db = db;
        _storage = storage;
        _userManager = userManager;
    }

    public async Task<ProfileDto?> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

        return user is null ? null : ToDto(user);
    }

    public async Task<ProfileDto?> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
            return null;

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.City = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim();
        user.About = string.IsNullOrWhiteSpace(request.About) ? null : request.About.Trim();
        user.ShowPhone = request.ShowPhone;
        user.ShowLastSeen = request.ShowLastSeen;

        await _db.SaveChangesAsync(ct);

        return ToDto(user);
    }

    public async Task<AvatarResult> SetAvatarAsync(Guid userId, Stream content, long length, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return AvatarResult.Fail(AvatarError.UserNotFound);

        if (length <= 0 || length > MaxAvatarBytes)
            return AvatarResult.Fail(AvatarError.TooLarge);

        // читаємо перші байти, щоб визначити справжній тип файлу
        var header = new byte[12];
        var read = 0;
        while (read < header.Length)
        {
            var n = await content.ReadAsync(header.AsMemory(read, header.Length - read), ct);
            if (n == 0) break;
            read += n;
        }

        var extension = ImageSignature.DetectExtension(header.AsSpan(0, read));
        if (extension is null)
            return AvatarResult.Fail(AvatarError.UnsupportedFormat);

        // збираємо файл з уже прочитаного заголовка і решти потоку
        using var full = new MemoryStream();
        await full.WriteAsync(header.AsMemory(0, read), ct);
        await content.CopyToAsync(full, ct);

        // перевірка фактичного розміру (length від клієнта може бути неточним)
        if (full.Length > MaxAvatarBytes)
            return AvatarResult.Fail(AvatarError.TooLarge);

        full.Position = 0;
        var newUrl = await _storage.SaveAsync(AvatarFolder, extension, full, ct);

        var oldUrl = user.AvatarUrl;
        user.AvatarUrl = newUrl;
        await _db.SaveChangesAsync(ct);

        if (!string.IsNullOrEmpty(oldUrl))
            await _storage.DeleteAsync(oldUrl, ct);

        return AvatarResult.Ok(ToDto(user));
    }

    public async Task<ProfileDto?> RemoveAvatarAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return null;

        var oldUrl = user.AvatarUrl;
        user.AvatarUrl = null;
        await _db.SaveChangesAsync(ct);

        if (!string.IsNullOrEmpty(oldUrl))
            await _storage.DeleteAsync(oldUrl, ct);

        return ToDto(user);
    }

    public async Task<PublicProfileDto?> GetPublicAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, ct);

        if (user is null)
            return null;

        var reviews = _db.Reviews.AsNoTracking().Where(r => r.SellerId == userId);
        var rating = await reviews.AverageAsync(r => (double?)r.Rating, ct);
        var reviewsCount = await reviews.CountAsync(ct);

        return new PublicProfileDto(
            user.Id,
            user.FirstName,
            user.LastName,
            user.City,
            user.About,
            user.AvatarUrl,
            user.CreatedAt,
            RatingRounding.Round(rating),
            reviewsCount);
    }
    
    public async Task<ChangePasswordResult> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ChangePasswordResult.Fail(ChangePasswordError.UserNotFound);

        if (request.NewPassword != request.ConfirmNewPassword)
            return ChangePasswordResult.Fail(ChangePasswordError.PasswordsDoNotMatch);

        if (request.NewPassword == request.CurrentPassword)
            return ChangePasswordResult.Fail(ChangePasswordError.SamePassword);

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "PasswordMismatch"))
                return ChangePasswordResult.Fail(ChangePasswordError.WrongCurrentPassword);

            return ChangePasswordResult.Fail(ChangePasswordError.WeakPassword,
                result.Errors.Select(e => e.Description).ToList());
        }

        // розлогінюємо всі пристрої
        var now = DateTime.UtcNow;
        var tokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in tokens)
            token.RevokedAt = now;
        await _db.SaveChangesAsync(ct);

        return ChangePasswordResult.Ok();
    }

    private static ProfileDto ToDto(User user) => new(
        user.Id,
        user.Email ?? string.Empty,
        user.PhoneNumber,
        user.FirstName,
        user.LastName,
        user.City,
        user.About,
        user.AvatarUrl,
        user.ShowPhone,
        user.ShowLastSeen,
        user.CreatedAt);
}