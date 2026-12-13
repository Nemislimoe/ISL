using ISL.Domain.Entities;

namespace ISL.Application.Listings;

public record CatalogQuery(
    string? Search = null,
    int? CategoryId = null,
    decimal? PriceFrom = null,
    decimal? PriceTo = null,
    ItemCondition? Condition = null,
    string? City = null,
    bool? Delivery = null,
    bool? SafeDeal = null,
    CatalogSort Sort = CatalogSort.Relevance,
    int Page = 1,
    int PageSize = 24,
    Guid? SellerId = null);