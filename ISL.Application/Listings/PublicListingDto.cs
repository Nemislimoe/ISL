using ISL.Domain.Entities;

namespace ISL.Application.Listings;

public record PublicListingDto(
    Guid Id,
    string Title,
    string Description,
    decimal? Price,
    bool IsNegotiable,
    bool AcceptsExchange,
    ItemCondition? Condition,
    string City,
    bool DeliveryAvailable,
    bool SafeDealAvailable,
    Dictionary<string, string> Attributes,
    IReadOnlyList<ListingImageDto> Images,
    IReadOnlyList<CategoryPathItemDto> CategoryPath,
    ListingSellerDto Seller,
    DateTime PublishedAt,
    bool IsFavorite,
    int FavoritesCount);