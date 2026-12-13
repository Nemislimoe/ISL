namespace ISL.Application.Profile;

public interface IProfileService
{
    Task<ProfileDto?> GetAsync(Guid userId, CancellationToken ct = default);

    Task<ProfileDto?> UpdateAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default);

    Task<AvatarResult> SetAvatarAsync(Guid userId, Stream content, long length, CancellationToken ct = default);

    Task<ProfileDto?> RemoveAvatarAsync(Guid userId, CancellationToken ct = default);
    
    Task<ChangePasswordResult> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default);
    
    Task<PublicProfileDto?> GetPublicAsync(Guid userId, CancellationToken ct = default);
}