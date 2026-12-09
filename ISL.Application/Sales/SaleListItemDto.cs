using ISL.Domain.Entities;

namespace ISL.Application.Sales;

public record SaleListItemDto(
    Guid Id,
    int Number,
    string BuyerName,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    decimal Total,
    DateTime PlacedAt,
    List<SaleItemDto> Items);