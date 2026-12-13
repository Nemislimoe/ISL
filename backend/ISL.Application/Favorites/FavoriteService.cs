using ISL.Application.Abstractions;
using ISL.Application.Listings;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Favorites;

public class FavoriteService : IFavoriteService
{
    private const int MaxPageSize = 50;

    private readonly IAppDbContext _db;

    public FavoriteService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<FavoriteError> AddAsync(Guid userId, Guid listingId, CancellationToken ct = default)
    {
        var sellerId = await _db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId && l.Status == ListingStatus.Published)
            .Select(l => (Guid?)l.SellerId)
            .FirstOrDefaultAsync(ct);

        if (sellerId is null)
            return FavoriteError.NotFound;

        if (sellerId == userId)
            return FavoriteError.OwnListing;

        if (await ExistsAsync(userId, listingId, ct))
            return FavoriteError.None;

        _db.Favorites.Add(new Favorite
        {
            UserId = userId,
            ListingId = listingId,
            CreatedAt = DateTime.UtcNow
        });

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // паралельний подвійний клік: запис уже створено іншим запитом
            if (!await ExistsAsync(userId, listingId, ct))
                throw;
        }

        return FavoriteError.None;
    }

    public async Task RemoveAsync(Guid userId, Guid listingId, CancellationToken ct = default)
    {
        var favorite = await _db.Favorites
            .FirstOrDefaultAsync(f => f.UserId == userId && f.ListingId == listingId, ct);

        if (favorite is null)
            return;

        _db.Favorites.Remove(favorite);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<CatalogPageDto> GetMineAsync(Guid userId, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var favorites = _db.Favorites
            .AsNoTracking()
            .Where(f => f.UserId == userId && f.Listing.Status == ListingStatus.Published);

        var total = await favorites.CountAsync(ct);

        var items = await favorites
            .OrderByDescending(f => f.CreatedAt)
            .ThenBy(f => f.ListingId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(f => new CatalogItemDto(
                f.Listing.Id,
                f.Listing.Title,
                f.Listing.Price,
                f.Listing.IsNegotiable,
                f.Listing.Condition,
                f.Listing.City,
                f.Listing.DeliveryAvailable,
                f.Listing.SafeDealAvailable,
                f.Listing.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                f.Listing.PublishedAt ?? f.Listing.CreatedAt,
                true))
            .ToListAsync(ct);

        return new CatalogPageDto(items, total, page, pageSize);
    }

    private Task<bool> ExistsAsync(Guid userId, Guid listingId, CancellationToken ct) =>
        _db.Favorites.AnyAsync(f => f.UserId == userId && f.ListingId == listingId, ct);
}