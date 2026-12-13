using ISL.Application.Listings;

namespace ISL.Application.Favorites;

public interface IFavoriteService
{
    Task<FavoriteError> AddAsync(Guid userId, Guid listingId, CancellationToken ct = default);
    Task RemoveAsync(Guid userId, Guid listingId, CancellationToken ct = default);
    Task<CatalogPageDto> GetMineAsync(Guid userId, int page, int pageSize, CancellationToken ct = default);
}