namespace ISL.Application.Listings;

public interface ICatalogService
{
    Task<CatalogPageDto> SearchAsync(CatalogQuery query, CancellationToken ct = default);
}