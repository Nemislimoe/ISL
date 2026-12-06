namespace ISL.Application.Listings;

public interface ICatalogService
{
    Task<CatalogPageDto> SearchAsync(CatalogQuery query, Guid? userId, CancellationToken ct = default);
    Task<CatalogPageDto?> GetByUserAsync(Guid sellerId, CatalogQuery query, Guid? userId, CancellationToken ct = default);
    Task<PublicListingDto?> GetAsync(Guid id, Guid? userId, CancellationToken ct = default);
    Task<IReadOnlyList<CatalogItemDto>?> GetSimilarAsync(Guid id, Guid? userId, CancellationToken ct = default);
    Task<IReadOnlyList<CategoryCountDto>> GetCategoryCountsAsync(string? search, CancellationToken ct = default);
}