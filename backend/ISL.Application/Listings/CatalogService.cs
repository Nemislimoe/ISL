using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using ISL.Application.Reviews;

namespace ISL.Application.Listings;

public class CatalogService : ICatalogService
{
    private const int MaxPageSize = 50;
    private const int MaxSearchWords = 5;
    private const int SimilarCount = 5;

    private readonly IAppDbContext _db;

    public CatalogService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<CatalogPageDto> SearchAsync(CatalogQuery query, Guid? userId, CancellationToken ct = default)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var uid = userId ?? Guid.Empty;
        var favorites = _db.Favorites.AsNoTracking();

        var listings = ApplySearch(
            _db.Listings.AsNoTracking().Where(l => l.Status == ListingStatus.Published),
            query.Search);

        if (query.SellerId is { } sellerId)
            listings = listings.Where(l => l.SellerId == sellerId);

        if (query.CategoryId is { } categoryId)
        {
            var categoryIds = await _db.Categories
                .Where(c => c.Id == categoryId || c.ParentId == categoryId)
                .Select(c => c.Id)
                .ToListAsync(ct);

            listings = listings.Where(l => categoryIds.Contains(l.CategoryId));
        }

        if (query.PriceFrom is { } from)
            listings = listings.Where(l => l.Price >= from);

        if (query.PriceTo is { } to)
            listings = listings.Where(l => l.Price <= to);

        if (query.Condition is { } condition)
            listings = listings.Where(l => l.Condition == condition);

        if (!string.IsNullOrWhiteSpace(query.City))
        {
            var city = query.City.Trim().ToLowerInvariant();
            listings = listings.Where(l => l.City.ToLower() == city);
        }

        if (query.Delivery == true)
            listings = listings.Where(l => l.DeliveryAvailable);

        if (query.SafeDeal == true)
            listings = listings.Where(l => l.SafeDealAvailable);

        var total = await listings.CountAsync(ct);

        var ordered = query.Sort switch
        {
            CatalogSort.PriceAsc => listings
                .OrderBy(l => l.Price == null)
                .ThenBy(l => l.Price)
                .ThenByDescending(l => l.PublishedAt)
                .ThenBy(l => l.Id),
            CatalogSort.PriceDesc => listings
                .OrderBy(l => l.Price == null)
                .ThenByDescending(l => l.Price)
                .ThenByDescending(l => l.PublishedAt)
                .ThenBy(l => l.Id),
            _ => listings
                .OrderByDescending(l => l.PublishedAt)
                .ThenBy(l => l.Id)
        };

        var items = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new CatalogItemDto(
                l.Id,
                l.Title,
                l.Price,
                l.IsNegotiable,
                l.Condition,
                l.City,
                l.DeliveryAvailable,
                l.SafeDealAvailable,
                l.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                l.PublishedAt ?? l.CreatedAt,
                favorites.Any(f => f.UserId == uid && f.ListingId == l.Id)))
            .ToListAsync(ct);

        return new CatalogPageDto(items, total, page, pageSize);
    }

    public async Task<CatalogPageDto?> GetByUserAsync(
        Guid sellerId, CatalogQuery query, Guid? userId, CancellationToken ct = default)
    {
        var exists = await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == sellerId && u.DeletedAt == null, ct);

        if (!exists)
            return null;

        return await SearchAsync(query with { SellerId = sellerId }, userId, ct);
    }

    public async Task<PublicListingDto?> GetAsync(Guid id, Guid? userId, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Seller)
            .Include(l => l.Images)
            .Include(l => l.Category).ThenInclude(c => c.Parent)
            .FirstOrDefaultAsync(l => l.Id == id && l.Status == ListingStatus.Published, ct);

        if (listing is null)
            return null;

        var path = new List<CategoryPathItemDto>();
        if (listing.Category.Parent is { } parent)
            path.Add(new CategoryPathItemDto(parent.Id, parent.Name));
        path.Add(new CategoryPathItemDto(listing.Category.Id, listing.Category.Name));

        var seller = listing.Seller;
        var sellerReviews = _db.Reviews.AsNoTracking().Where(r => r.SellerId == seller.Id);
        var rating = await sellerReviews.AverageAsync(r => (double?)r.Rating, ct);
        var reviewsCount = await sellerReviews.CountAsync(ct);

        var sellerDto = new ListingSellerDto(
            seller.Id,
            seller.FirstName,
            seller.LastName,
            seller.AvatarUrl,
            seller.City,
            seller.CreatedAt,
            seller.ShowPhone,
            seller.ShowLastSeen ? seller.LastSeenAt : null,
            RatingRounding.Round(rating),
            reviewsCount);

        var images = listing.Images
            .OrderBy(i => i.SortOrder)
            .Select(i => new ListingImageDto(i.Id, i.Url, i.SortOrder))
            .ToList();

        var uid = userId ?? Guid.Empty;
        var isFavorite = await _db.Favorites
            .AnyAsync(f => f.UserId == uid && f.ListingId == id, ct);
        var favoritesCount = await _db.Favorites
            .CountAsync(f => f.ListingId == id, ct);

        return new PublicListingDto(
            listing.Id,
            listing.Title,
            listing.Description,
            listing.Price,
            listing.IsNegotiable,
            listing.AcceptsExchange,
            listing.Condition,
            listing.City,
            listing.DeliveryAvailable,
            listing.SafeDealAvailable,
            listing.Attributes,
            images,
            path,
            sellerDto,
            listing.PublishedAt ?? listing.CreatedAt,
            isFavorite,
            favoritesCount);
    }

    public async Task<IReadOnlyList<CatalogItemDto>?> GetSimilarAsync(Guid id, Guid? userId, CancellationToken ct = default)
    {
        var categoryId = await _db.Listings
            .AsNoTracking()
            .Where(l => l.Id == id && l.Status == ListingStatus.Published)
            .Select(l => (int?)l.CategoryId)
            .FirstOrDefaultAsync(ct);

        if (categoryId is null)
            return null;

        var uid = userId ?? Guid.Empty;
        var favorites = _db.Favorites.AsNoTracking();

        return await _db.Listings
            .AsNoTracking()
            .Where(l => l.Status == ListingStatus.Published && l.CategoryId == categoryId && l.Id != id)
            .OrderByDescending(l => l.PublishedAt)
            .ThenBy(l => l.Id)
            .Take(SimilarCount)
            .Select(l => new CatalogItemDto(
                l.Id,
                l.Title,
                l.Price,
                l.IsNegotiable,
                l.Condition,
                l.City,
                l.DeliveryAvailable,
                l.SafeDealAvailable,
                l.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                l.PublishedAt ?? l.CreatedAt,
                favorites.Any(f => f.UserId == uid && f.ListingId == l.Id)))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CategoryCountDto>> GetCategoryCountsAsync(string? search, CancellationToken ct = default)
    {
        var listings = ApplySearch(
            _db.Listings.AsNoTracking().Where(l => l.Status == ListingStatus.Published),
            search);

        var ownCounts = await listings
            .GroupBy(l => l.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);

        var categories = await _db.Categories
            .AsNoTracking()
            .Select(c => new { c.Id, c.ParentId })
            .ToListAsync(ct);

        var result = new List<CategoryCountDto>();
        foreach (var category in categories)
        {
            var count = ownCounts.GetValueOrDefault(category.Id);
            foreach (var child in categories.Where(c => c.ParentId == category.Id))
                count += ownCounts.GetValueOrDefault(child.Id);

            if (count > 0)
                result.Add(new CategoryCountDto(category.Id, count));
        }

        return result;
    }

    private static IQueryable<Listing> ApplySearch(IQueryable<Listing> listings, string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return listings;

        var words = search
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(MaxSearchWords)
            .Select(w => w.ToLowerInvariant());

        foreach (var word in words)
        {
            var w = word;
            listings = listings.Where(l =>
                l.Title.ToLower().Contains(w) || l.Description.ToLower().Contains(w));
        }

        return listings;
    }
}