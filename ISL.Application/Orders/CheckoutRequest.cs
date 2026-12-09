using ISL.Domain.Entities;

namespace ISL.Application.Orders;

public record CheckoutRequest(
    List<Guid> CartItemIds,
    DeliveryMethod DeliveryMethod,
    PaymentMethod PaymentMethod,
    string ContactFirstName,
    string ContactLastName,
    string ContactPhone,
    string ContactEmail,
    string? City,
    string? Details,
    bool AcceptTerms);