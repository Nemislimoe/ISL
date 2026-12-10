namespace ISL.Application.Profile;

public record PublicProfileDto(
    Guid Id,
    string FirstName,
    string LastName,
    string? City,
    string? About,
    string? AvatarUrl,
    DateTime CreatedAt,
    double? Rating,
    int ReviewsCount);