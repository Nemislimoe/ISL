namespace ISL.Domain.Entities;

public class Listing
{
    public Guid Id { get; set; }

    public Guid SellerId { get; set; }
    public User Seller { get; set; } = null!;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ItemCondition? Condition { get; set; }

    public decimal? Price { get; set; }
    public bool IsNegotiable { get; set; }
    public bool AcceptsExchange { get; set; }

    public string City { get; set; } = string.Empty;
    public bool DeliveryAvailable { get; set; } = true;
    public bool SafeDealAvailable { get; set; } = true;

    public Dictionary<string, string> Attributes { get; set; } = [];
    public List<ListingImage> Images { get; set; } = [];

    public ListingStatus Status { get; set; } = ListingStatus.Draft;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
}