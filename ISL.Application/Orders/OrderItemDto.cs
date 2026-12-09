namespace ISL.Application.Orders;

public record OrderItemDto(
    Guid Id,
    Guid ListingId,
    string Title,
    decimal? Price,
    string? ImageUrl);