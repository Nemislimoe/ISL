namespace ISL.Domain.Entities;

public class OrderItem
{
    public Guid Id { get; set; }

    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public Guid ListingId { get; set; }
    public Listing Listing { get; set; } = null!;

    // знімки на момент замовлення
    public string Title { get; set; } = string.Empty;
    public decimal? Price { get; set; }
    public string? ImageUrl { get; set; }
}