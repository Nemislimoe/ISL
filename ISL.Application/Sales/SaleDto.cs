using ISL.Domain.Entities;

namespace ISL.Application.Sales;

public record SaleDto(
    Guid Id,
    int Number,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    DeliveryMethod DeliveryMethod,
    decimal Total,
    string BuyerFirstName,
    string BuyerLastName,
    string BuyerPhone,
    string BuyerEmail,
    string? DeliveryCity,
    string? DeliveryDetails,
    string? TrackingNumber,
    CancelReason? CancelReason,
    string? CancelComment,
    DateTime PlacedAt,
    DateTime? PaidAt,
    DateTime? ShippedAt,
    DateTime? InTransitAt,
    DateTime? DeliveredAt,
    DateTime? CancelledAt,
    List<SaleItemDto> Items);