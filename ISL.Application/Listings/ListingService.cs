using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Listings;

public class ListingService : IListingService
{
    private const int MaxTitle = 70;
    private const int MaxDescription = 4000;
    private const int MaxCity = 100;
    private const int MaxAttributes = 20;
    private const int MaxAttributeKey = 50;
    private const int MaxAttributeValue = 200;
    private const decimal MaxPrice = 9_999_999_999.99m;

    private readonly IAppDbContext _db;

    public ListingService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<ListingResult> CreateDraftAsync(Guid sellerId, SaveListingRequest request, CancellationToken ct = default)
    {
        var errors = Validate(request);
        if (errors.Count > 0)
            return ListingResult.Fail(ListingError.ValidationFailed, errors);

        var categoryExists = await _db.Categories.AnyAsync(c => c.Id == request.CategoryId, ct);
        if (!categoryExists)
            return ListingResult.Fail(ListingError.CategoryNotFound);

        var hasChildren = await _db.Categories.AnyAsync(c => c.ParentId == request.CategoryId, ct);
        if (hasChildren)
            return ListingResult.Fail(ListingError.CategoryNotLeaf);

        var city = request.City?.Trim();
        if (string.IsNullOrEmpty(city))
        {
            city = await _db.Users
                .Where(u => u.Id == sellerId)
                .Select(u => u.City)
                .FirstOrDefaultAsync(ct);
        }

        var now = DateTime.UtcNow;
        var listing = new Listing
        {
            Id = Guid.NewGuid(),
            SellerId = sellerId,
            CategoryId = request.CategoryId,
            Title = request.Title?.Trim() ?? string.Empty,
            Description = request.Description?.Trim() ?? string.Empty,
            Condition = request.Condition,
            IsNegotiable = request.IsNegotiable,
            Price = request.IsNegotiable ? null : request.Price,
            AcceptsExchange = request.AcceptsExchange,
            City = city ?? string.Empty,
            DeliveryAvailable = request.DeliveryAvailable,
            SafeDealAvailable = request.SafeDealAvailable,
            Attributes = CleanAttributes(request.Attributes),
            Status = ListingStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Listings.Add(listing);
        await _db.SaveChangesAsync(ct);

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingDto?> GetMineAsync(Guid sellerId, Guid listingId, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .AsNoTracking()
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        return listing is null ? null : ToDto(listing);
    }

    private static List<string> Validate(SaveListingRequest request)
    {
        var errors = new List<string>();

        if ((request.Title?.Trim().Length ?? 0) > MaxTitle)
            errors.Add($"Назва має бути не довшою за {MaxTitle} символів.");

        if ((request.Description?.Trim().Length ?? 0) > MaxDescription)
            errors.Add($"Опис має бути не довшим за {MaxDescription} символів.");

        if ((request.City?.Trim().Length ?? 0) > MaxCity)
            errors.Add($"Місто має бути не довшим за {MaxCity} символів.");

        if (!request.IsNegotiable && request.Price is not null
            && (request.Price <= 0 || request.Price > MaxPrice))
            errors.Add("Ціна має бути більшою за 0 і не перевищувати 9 999 999 999,99.");

        if (request.Attributes is not null)
        {
            if (request.Attributes.Count > MaxAttributes)
                errors.Add($"Характеристик має бути не більше {MaxAttributes}.");

            foreach (var (key, value) in request.Attributes)
            {
                var k = key.Trim();
                if (k.Length == 0 || k.Length > MaxAttributeKey)
                    errors.Add($"Назва характеристики має містити від 1 до {MaxAttributeKey} символів.");

                if ((value?.Trim().Length ?? 0) > MaxAttributeValue)
                    errors.Add($"Значення характеристики має бути не довшим за {MaxAttributeValue} символів.");
            }
        }

        return errors;
    }

    private static Dictionary<string, string> CleanAttributes(Dictionary<string, string>? attributes)
    {
        var result = new Dictionary<string, string>();
        if (attributes is null)
            return result;

        foreach (var (key, value) in attributes)
            result[key.Trim()] = value?.Trim() ?? string.Empty;

        return result;
    }

    private static ListingDto ToDto(Listing l) => new(
        l.Id,
        l.SellerId,
        l.CategoryId,
        l.Title,
        l.Description,
        l.Condition,
        l.Price,
        l.IsNegotiable,
        l.AcceptsExchange,
        l.City,
        l.DeliveryAvailable,
        l.SafeDealAvailable,
        l.Attributes,
        l.Status,
        l.Images
            .OrderBy(i => i.SortOrder)
            .Select(i => new ListingImageDto(i.Id, i.Url, i.SortOrder))
            .ToList(),
        l.CreatedAt,
        l.UpdatedAt,
        l.PublishedAt);
}