namespace ISL.Application.Sales;

public record SaleItemDto(
    Guid Id,
    Guid ListingId,
    string Title,
    decimal? Price,
    string? ImageUrl);