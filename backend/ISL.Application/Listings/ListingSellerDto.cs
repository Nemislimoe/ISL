namespace ISL.Application.Listings;

public record ListingSellerDto(
    Guid Id,
    string FirstName,
    string LastName,
    string? AvatarUrl,
    string? City,
    DateTime MemberSince,
    bool ShowPhone,
    DateTime? LastSeenAt,
    double? Rating,
    int ReviewsCount);