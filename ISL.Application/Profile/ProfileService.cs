using ISL.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Profile;

public class ProfileService : IProfileService
{
    private readonly IAppDbContext _db;

    public ProfileService(IAppDbContext db)
    {
        _db = db;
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