using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Sellers;

public class SellerService : ISellerService
{
    private const int MaxPageSize = 50;
    private const int MaxSearchWords = 5;

    private readonly IAppDbContext _db;

    public SellerService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<SellersPageDto> SearchAsync(SellersQuery query, CancellationToken ct = default)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        var published = _db.Listings
            .AsNoTracking()
            .Where(l => l.Status == ListingStatus.Published);

        var sellers = _db.Users
            .AsNoTracking()
            .Where(u => published.Any(l => l.SellerId == u.Id));

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var words = query.Search
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(MaxSearchWords)
                .Select(w => w.ToLowerInvariant());

            foreach (var word in words)
            {
                var w = word;
                sellers = sellers.Where(u => (u.FirstName + " " + u.LastName).ToLower().Contains(w));
            }
        }

        var total = await sellers.CountAsync(ct);

        var projected = sellers.Select(u => new
        {
            u.Id,
            u.FirstName,
            u.LastName,
            u.AvatarUrl,
            u.City,
            u.CreatedAt,
            Count = published.Count(l => l.SellerId == u.Id)
        });

        var ordered = query.Sort == SellerSort.Listings
            ? projected.OrderByDescending(x => x.Count).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            : projected.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id);

        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows
            .Select(x => new SellerListItemDto(
                x.Id, x.FirstName, x.LastName, x.AvatarUrl, x.City, x.Count, x.CreatedAt))
            .ToList();

        return new SellersPageDto(items, total, page, pageSize);
    }
}