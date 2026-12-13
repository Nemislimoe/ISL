namespace ISL.Application.Profile;

public record ProfileDto(
    Guid Id,
    string Email,
    string? Phone,
    string FirstName,
    string LastName,
    string? City,
    string? About,
    string? AvatarUrl,
    bool ShowPhone,
    bool ShowLastSeen,
    DateTime CreatedAt);