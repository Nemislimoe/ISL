using ISL.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Profile;

public class ProfileService : IProfileService
{
    private const long MaxAvatarBytes = 5 * 1024 * 1024;
    private const string AvatarFolder = "avatars";

    private readonly IAppDbContext _db;
    private readonly IFileStorage _storage;

    public ProfileService(IAppDbContext db, IFileStorage storage)
    {
        _db = db;
        _storage = storage;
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

    private static ProfileDto ToDto(Domain.Entities.User user) => new(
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