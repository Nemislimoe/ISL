namespace ISL.Application.Listings;

public record CatalogPageDto(
    IReadOnlyList<CatalogItemDto> Items,
    int Total,
    int Page,
    int PageSize);