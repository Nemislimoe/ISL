using ISL.Domain.Entities;

namespace ISL.Application.Orders;

public record OrderListItemDto(
    Guid Id,
    int Number,
    Guid SellerId,
    string SellerName,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    decimal Total,
    DateTime PlacedAt,
    List<OrderItemDto> Items);