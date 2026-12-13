using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using ISL.Application.Reviews;

namespace ISL.Application.Cart;

public class CartService : ICartService
{
    private readonly IAppDbContext _db;

    public CartService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<List<CartItemDto>> GetMineAsync(Guid userId, CancellationToken ct = default)
    {
        var reviews = _db.Reviews.AsNoTracking();

        var items = await _db.CartItems
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Select(c => new CartItemDto(
                c.Id,
                c.ListingId,
                c.Listing.Title,
                c.Listing.Price,
                c.Listing.IsNegotiable,
                c.Listing.City,
                c.Listing.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                c.Listing.SellerId,
                c.Listing.Seller.FirstName + " " + c.Listing.Seller.LastName,
                c.Listing.DeliveryAvailable,
                c.Listing.SafeDealAvailable,
                c.Listing.Status == ListingStatus.Published,
                c.CreatedAt,
                reviews.Where(r => r.SellerId == c.Listing.SellerId).Average(r => (double?)r.Rating),
                reviews.Count(r => r.SellerId == c.Listing.SellerId)))
            .ToListAsync(ct);

        return items
            .Select(i => i with { SellerRating = RatingRounding.Round(i.SellerRating) })
            .ToList();
    }

    public async Task<CartError> AddAsync(Guid userId, Guid listingId, CancellationToken ct = default)
    {
        var sellerId = await _db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId && l.Status == ListingStatus.Published)
            .Select(l => (Guid?)l.SellerId)
            .FirstOrDefaultAsync(ct);

        if (sellerId is null)
            return CartError.NotFound;

        if (sellerId == userId)
            return CartError.OwnListing;

        if (await ExistsAsync(userId, listingId, ct))
            return CartError.None;

        _db.CartItems.Add(new CartItem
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

        return CartError.None;
    }

    public async Task RemoveAsync(Guid userId, Guid listingId, CancellationToken ct = default)
    {
        var item = await _db.CartItems
            .FirstOrDefaultAsync(c => c.UserId == userId && c.ListingId == listingId, ct);

        if (item is null)
            return;

        _db.CartItems.Remove(item);
        await _db.SaveChangesAsync(ct);
    }

    private Task<bool> ExistsAsync(Guid userId, Guid listingId, CancellationToken ct) =>
        _db.CartItems.AnyAsync(c => c.UserId == userId && c.ListingId == listingId, ct);
}