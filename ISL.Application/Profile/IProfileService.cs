namespace ISL.Application.Profile;

public interface IProfileService
{
    Task<ProfileDto?> GetAsync(Guid userId, CancellationToken ct = default);

    Task<ProfileDto?> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default);
}