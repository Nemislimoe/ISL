namespace ISL.Domain.Entities;

public class Order
{
    public Guid Id { get; set; }

    // людський номер, 7 цифр (з послідовності Postgres)
    public int Number { get; set; }

    public Guid BuyerId { get; set; }
    public User Buyer { get; set; } = null!;

    public Guid SellerId { get; set; }
    public User Seller { get; set; } = null!;

    public OrderStatus Status { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public DeliveryMethod DeliveryMethod { get; set; }

    public decimal Total { get; set; }

    // знімок контактів покупця
    public string ContactFirstName { get; set; } = string.Empty;
    public string ContactLastName { get; set; } = string.Empty;
    public string ContactPhone { get; set; } = string.Empty;
    public string ContactEmail { get; set; } = string.Empty;

    // знімок адреси (для Meetup порожні)
    public string? DeliveryCity { get; set; }
    public string? DeliveryDetails { get; set; }

    public string? TrackingNumber { get; set; }

    public CancelReason? CancelReason { get; set; }
    public string? CancelComment { get; set; }

    public DateTime PlacedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? InTransitAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    public List<OrderItem> Items { get; set; } = [];
}