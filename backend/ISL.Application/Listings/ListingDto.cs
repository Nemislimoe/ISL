using ISL.Domain.Entities;

namespace ISL.Application.Listings;

public record ListingDto(
    Guid Id,
    Guid SellerId,
    int CategoryId,
    string Title,
    string Description,
    ItemCondition? Condition,
    decimal? Price,
    bool IsNegotiable,
    bool AcceptsExchange,
    string City,
    bool DeliveryAvailable,
    bool SafeDealAvailable,
    Dictionary<string, string> Attributes,
    ListingStatus Status,
    List<ListingImageDto> Images,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? PublishedAt);