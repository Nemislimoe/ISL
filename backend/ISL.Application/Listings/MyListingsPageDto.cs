using ISL.Domain.Entities;

namespace ISL.Application.Listings;

public record MyListingItemDto(
    Guid Id,
    string Title,
    decimal? Price,
    bool IsNegotiable,
    ListingStatus Status,
    string City,
    string? MainImageUrl,
    DateTime? PublishedAt,
    DateTime UpdatedAt,
    int FavoritesCount);

public record ListingCountsDto(int Active, int Inactive, int Sold);

public record MyListingsPageDto(
    List<MyListingItemDto> Items,
    int Total,
    int Page,
    int PageSize,
    ListingCountsDto Counts);