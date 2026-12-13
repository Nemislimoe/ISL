namespace ISL.Application.Cart;

public record CartItemDto(
    Guid Id,
    Guid ListingId,
    string Title,
    decimal? Price,
    bool IsNegotiable,
    string? City,
    string? ImageUrl,
    Guid SellerId,
    string SellerName,
    bool DeliveryAvailable,
    bool SafeDealAvailable,
    bool IsAvailable,
    DateTime AddedAt,
    double? SellerRating,
    int SellerReviewsCount);