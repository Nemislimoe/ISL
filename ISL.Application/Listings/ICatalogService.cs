namespace ISL.Application.Listings;

public interface ICatalogService
{
    Task<CatalogPageDto> SearchAsync(CatalogQuery query, CancellationToken ct = default);
    Task<PublicListingDto?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<CatalogItemDto>?> GetSimilarAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<CategoryCountDto>> GetCategoryCountsAsync(string? search, CancellationToken ct = default);
}