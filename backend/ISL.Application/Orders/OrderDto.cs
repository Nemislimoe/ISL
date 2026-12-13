using ISL.Application.Reviews;
using ISL.Domain.Entities;

namespace ISL.Application.Orders;

public record OrderDto(
    Guid Id,
    int Number,
    Guid SellerId,
    string SellerName,
    OrderStatus Status,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    DeliveryMethod DeliveryMethod,
    decimal Total,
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
    List<OrderItemDto> Items,
    bool CanReview = false,
    ReviewDto? Review = null);