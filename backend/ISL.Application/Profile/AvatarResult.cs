namespace ISL.Application.Profile;

public enum AvatarError
{
    None,
    UserNotFound,
    TooLarge,
    UnsupportedFormat
}

public record AvatarResult(AvatarError Error, ProfileDto? Profile)
{
    public static AvatarResult Fail(AvatarError error) => new(error, null);
    public static AvatarResult Ok(ProfileDto profile) => new(AvatarError.None, profile);
}