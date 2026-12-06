using ISL.Domain.Entities;

namespace ISL.Application.Listings;

public record CatalogItemDto(
    Guid Id,
    string Title,
    decimal? Price,
    bool IsNegotiable,
    ItemCondition? Condition,
    string City,
    bool DeliveryAvailable,
    bool SafeDealAvailable,
    string? MainImageUrl,
    DateTime PublishedAt,
    bool IsFavorite);