using ISL.Domain.Entities;

namespace ISL.Application.Addresses;

public record DeliveryAddressDto(
    Guid Id,
    string Name,
    DeliveryMethod Method,
    string City,
    string Details,
    string RecipientName,
    string Phone,
    bool IsPrimary);