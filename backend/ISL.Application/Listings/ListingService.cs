using ISL.Application.Abstractions;
using ISL.Application.Profile;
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
    private const int MaxImages = 10;
    private const long MaxImageBytes = 10 * 1024 * 1024;
    private const string ImageFolder = "listings";
    private const int MaxPageSize = 50;

    private readonly IAppDbContext _db;
    private readonly IFileStorage _storage;

    public ListingService(IAppDbContext db, IFileStorage storage)
    {
        _db = db;
        _storage = storage;
    }

    public async Task<ListingResult> CreateDraftAsync(Guid sellerId, SaveListingRequest request, CancellationToken ct = default)
    {
        var error = await CheckRequestAsync(request, ct);
        if (error is not null)
            return error;

        var now = DateTime.UtcNow;
        var listing = new Listing
        {
            Id = Guid.NewGuid(),
            SellerId = sellerId,
            Status = ListingStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now
        };

        await ApplyAsync(listing, request, ct);

        _db.Listings.Add(listing);
        await _db.SaveChangesAsync(ct);

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingResult> UpdateAsync(Guid sellerId, Guid listingId, SaveListingRequest request, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        if (listing is null)
            return ListingResult.Fail(ListingError.NotFound);

        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Published))
            return ListingResult.Fail(ListingError.NotEditable);

        var error = await CheckRequestAsync(request, ct);
        if (error is not null)
            return error;

        await ApplyAsync(listing, request, ct);

        // опубліковане оголошення не можна зробити неповним
        if (listing.Status == ListingStatus.Published)
        {
            var incomplete = CheckComplete(listing);
            if (incomplete.Count > 0)
                return ListingResult.Fail(ListingError.ValidationFailed, incomplete);
        }

        listing.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingResult> PublishAsync(Guid sellerId, Guid listingId, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        if (listing is null)
            return ListingResult.Fail(ListingError.NotFound);

        if (listing.Status != ListingStatus.Draft)
            return ListingResult.Fail(ListingError.NotEditable);

        var errors = CheckComplete(listing);
        if (errors.Count > 0)
            return ListingResult.Fail(ListingError.ValidationFailed, errors);

        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.Published;
        listing.PublishedAt = now;
        listing.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingResult> DeactivateAsync(Guid sellerId, Guid listingId, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        if (listing is null)
            return ListingResult.Fail(ListingError.NotFound);

        var now = DateTime.UtcNow;

        // умова в самому UPDATE: паралельне замовлення могло щойно зарезервувати товар
        var updated = await _db.Listings
            .Where(l => l.Id == listingId && l.SellerId == sellerId && l.Status == ListingStatus.Published)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Status, ListingStatus.Archived)
                .SetProperty(l => l.UpdatedAt, now), ct);

        if (updated == 0)
            return ListingResult.Fail(ListingError.NotEditable);

        listing.Status = ListingStatus.Archived;
        listing.UpdatedAt = now;

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingResult> ActivateAsync(Guid sellerId, Guid listingId, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        if (listing is null)
            return ListingResult.Fail(ListingError.NotFound);

        if (listing.Status != ListingStatus.Archived)
            return ListingResult.Fail(ListingError.NotEditable);

        var errors = CheckComplete(listing);
        if (errors.Count > 0)
            return ListingResult.Fail(ListingError.ValidationFailed, errors);

        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.Published;
        listing.PublishedAt ??= now;
        listing.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingResult> AddImageAsync(Guid sellerId, Guid listingId, Stream content, long length, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        if (listing is null)
            return ListingResult.Fail(ListingError.NotFound);

        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Published))
            return ListingResult.Fail(ListingError.NotEditable);

        if (listing.Images.Count >= MaxImages)
            return ListingResult.Fail(ListingError.TooManyImages);

        if (length <= 0 || length > MaxImageBytes)
            return ListingResult.Fail(ListingError.ImageTooLarge);

        // визначаємо справжній тип файлу за першими байтами
        var header = new byte[12];
        var read = 0;
        while (read < header.Length)
        {
            var n = await content.ReadAsync(header.AsMemory(read, header.Length - read), ct);
            if (n == 0) break;
            read += n;
        }

        var extension = ImageSignature.DetectExtension(header.AsSpan(0, read));
        if (extension is null)
            return ListingResult.Fail(ListingError.UnsupportedImageFormat);

        using var full = new MemoryStream();
        await full.WriteAsync(header.AsMemory(0, read), ct);
        await content.CopyToAsync(full, ct);

        // фактичний розмір (length від клієнта може бути неточним)
        if (full.Length > MaxImageBytes)
            return ListingResult.Fail(ListingError.ImageTooLarge);

        full.Position = 0;
        var url = await _storage.SaveAsync(ImageFolder, extension, full, ct);

        var image = new ListingImage
        {
            Id = Guid.NewGuid(),
            ListingId = listing.Id,
            Url = url,
            SortOrder = listing.Images.Count == 0 ? 0 : listing.Images.Max(i => i.SortOrder) + 1,
            CreatedAt = DateTime.UtcNow
        };

        _db.ListingImages.Add(image);
        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return ListingResult.Ok(ToDto(listing));
    }

    public async Task<ListingResult> DeleteImageAsync(Guid sellerId, Guid listingId, Guid imageId, CancellationToken ct = default)
    {
        var listing = await _db.Listings
            .Include(l => l.Images)
            .FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, ct);

        if (listing is null)
            return ListingResult.Fail(ListingError.NotFound);

        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Published))
            return ListingResult.Fail(ListingError.NotEditable);

        var image = listing.Images.FirstOrDefault(i => i.Id == imageId);
        if (image is null)
            return ListingResult.Fail(ListingError.NotFound);

        if (listing.Status == ListingStatus.Published && listing.Images.Count == 1)
            return ListingResult.Fail(ListingError.ValidationFailed,
                ["В опублікованому оголошенні має лишатися щонайменше одне фото."]);

        var url = image.Url;

        _db.ListingImages.Remove(image);
        listing.Images.Remove(image);

        // перераховуємо порядок без пропусків: перше фото знову головне
        var order = 0;
        foreach (var rest in listing.Images.OrderBy(i => i.SortOrder))
            rest.SortOrder = order++;

        listing.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _storage.DeleteAsync(url, ct);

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

    public async Task<MyListingsPageDto> GetMineListAsync(Guid sellerId, ListingTab tab, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var mine = _db.Listings.AsNoTracking().Where(l => l.SellerId == sellerId);

        // лічильники вкладок не залежать від пошуку
        var byStatus = await mine
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int CountOf(params ListingStatus[] statuses) =>
            byStatus.Where(x => statuses.Contains(x.Status)).Sum(x => x.Count);

        var counts = new ListingCountsDto(
            CountOf(ListingStatus.Published, ListingStatus.Reserved),
            CountOf(ListingStatus.Draft, ListingStatus.Archived),
            CountOf(ListingStatus.Sold));

        IQueryable<Listing> query = tab switch
        {
            ListingTab.Active => mine.Where(l => l.Status == ListingStatus.Published || l.Status == ListingStatus.Reserved),
            ListingTab.Sold => mine.Where(l => l.Status == ListingStatus.Sold),
            _ => mine.Where(l => l.Status == ListingStatus.Draft || l.Status == ListingStatus.Archived)
        };

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var lower = term.ToLower();
            query = query.Where(l => l.Title.ToLower().Contains(lower));
        }

        var total = await query.CountAsync(ct);

        var favorites = _db.Favorites.AsNoTracking();
        
        var items = await query
            .OrderByDescending(l => l.UpdatedAt)
            .ThenBy(l => l.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new MyListingItemDto(
                l.Id,
                l.Title,
                l.Price,
                l.IsNegotiable,
                l.Status,
                l.City,
                l.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                l.PublishedAt,
                l.UpdatedAt,
                favorites.Count(f => f.ListingId == l.Id)))
            .ToListAsync(ct);

        return new MyListingsPageDto(items, total, page, pageSize, counts);
    }

    public async Task<string?> GetPhoneAsync(Guid listingId, CancellationToken ct = default)
    {
        return await _db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId
                        && l.Status == ListingStatus.Published
                        && l.Seller.ShowPhone)
            .Select(l => l.Seller.PhoneNumber)
            .FirstOrDefaultAsync(ct);
    }
    
    // перевірка запиту: поля та категорія (повертає null, якщо все гаразд)
    private async Task<ListingResult?> CheckRequestAsync(SaveListingRequest request, CancellationToken ct)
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

        return null;
    }

    // переносить поля запиту в оголошення; порожнє місто береться з профілю продавця
    private async Task ApplyAsync(Listing listing, SaveListingRequest request, CancellationToken ct)
    {
        var city = request.City?.Trim();
        if (string.IsNullOrEmpty(city))
        {
            city = await _db.Users
                .Where(u => u.Id == listing.SellerId)
                .Select(u => u.City)
                .FirstOrDefaultAsync(ct);
        }

        listing.CategoryId = request.CategoryId;
        listing.Title = request.Title?.Trim() ?? string.Empty;
        listing.Description = request.Description?.Trim() ?? string.Empty;
        listing.Condition = request.Condition;
        listing.IsNegotiable = request.IsNegotiable;
        listing.Price = request.IsNegotiable ? null : request.Price;
        listing.AcceptsExchange = request.AcceptsExchange;
        listing.City = city ?? string.Empty;
        listing.DeliveryAvailable = request.DeliveryAvailable;
        listing.SafeDealAvailable = request.SafeDealAvailable;
        listing.Attributes = CleanAttributes(request.Attributes);
    }

    // чи заповнено все, що потрібно для публікації
    private static List<string> CheckComplete(Listing listing)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(listing.Title))
            errors.Add("Вкажіть назву.");

        if (listing.Condition is null)
            errors.Add("Вкажіть стан речі.");

        if (string.IsNullOrWhiteSpace(listing.City))
            errors.Add("Вкажіть місто.");

        if (!listing.IsNegotiable && listing.Price is null)
            errors.Add("Вкажіть ціну або позначте «Договірна».");

        if (listing.Images.Count == 0)
            errors.Add("Додайте щонайменше одне фото.");

        return errors;
    }

    private static List<string> Validate(SaveListingRequest request)
    {
        var errors = new List<string>();
        
        if (request.Condition is { } condition && !Enum.IsDefined(condition))
            errors.Add("Невірний стан речі.");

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