using ISL.Domain.Entities;

namespace ISL.Application.Listings;

public record SaveListingRequest(
    int CategoryId,
    string? Title,
    string? Description,
    ItemCondition? Condition,
    decimal? Price,
    bool IsNegotiable,
    bool AcceptsExchange,
    string? City,
    bool DeliveryAvailable = true,
    bool SafeDealAvailable = true,
    Dictionary<string, string>? Attributes = null);