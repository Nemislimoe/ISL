using ISL.Application.Abstractions;
using ISL.Application.Orders;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace ISL.Application.Sales;

public class SalesService : ISalesService
{
    private const int MaxPageSize = 50;
    private static readonly Regex TrackingNumberFormat = new("^[A-Z0-9]{8,30}$", RegexOptions.Compiled);

    private readonly IAppDbContext _db;

    public SalesService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<SalesPageDto> GetListAsync(Guid sellerId, OrderTab tab, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var mine = VisibleTo(sellerId);

        // лічильники вкладок не залежать від пошуку
        var byStatus = await mine
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int CountOf(params OrderStatus[] statuses) =>
            byStatus.Where(x => statuses.Contains(x.Status)).Sum(x => x.Count);

        var active = CountOf(OrderStatus.Placed, OrderStatus.Shipped, OrderStatus.InTransit);
        var completed = CountOf(OrderStatus.Delivered);
        var cancelled = CountOf(OrderStatus.Cancelled);
        var counts = new OrderCountsDto(active + completed + cancelled, active, completed, cancelled);

        IQueryable<Order> query = tab switch
        {
            OrderTab.Active => mine.Where(o => o.Status == OrderStatus.Placed
                                               || o.Status == OrderStatus.Shipped
                                               || o.Status == OrderStatus.InTransit),
            OrderTab.Completed => mine.Where(o => o.Status == OrderStatus.Delivered),
            OrderTab.Cancelled => mine.Where(o => o.Status == OrderStatus.Cancelled),
            _ => mine
        };

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var lower = term.ToLower();
            var number = 0;
            var byNumber = term.All(char.IsDigit) && int.TryParse(term, out number);

            query = query.Where(o => o.Items.Any(i => i.Title.ToLower().Contains(lower))
                                     || (byNumber && o.Number == number));
        }

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(o => o.PlacedAt)
            .ThenBy(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new
            {
                o.Id,
                o.Number,
                o.ContactFirstName,
                o.ContactLastName,
                o.Status,
                o.PaymentStatus,
                o.PaymentMethod,
                o.Total,
                o.PlacedAt,
                Items = o.Items.Select(i => new SaleItemDto(i.Id, i.ListingId, i.Title, i.Price, i.ImageUrl)).ToList()
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new SaleListItemDto(
            r.Id,
            r.Number,
            ShortName(r.ContactFirstName, r.ContactLastName),
            r.Status,
            r.PaymentStatus,
            r.PaymentMethod,
            r.Total,
            r.PlacedAt,
            r.Items)).ToList();

        return new SalesPageDto(items, total, page, pageSize, counts);
    }

    public async Task<SaleDto?> GetAsync(Guid sellerId, Guid orderId, CancellationToken ct = default)
    {
        var order = await VisibleTo(sellerId)
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

        return order is null ? null : new SaleDto(
            order.Id,
            order.Number,
            order.Status,
            order.PaymentStatus,
            order.PaymentMethod,
            order.DeliveryMethod,
            order.Total,
            order.ContactFirstName,
            order.ContactLastName,
            order.ContactPhone,
            order.ContactEmail,
            order.DeliveryCity,
            order.DeliveryDetails,
            order.TrackingNumber,
            order.CancelReason,
            order.CancelComment,
            order.PlacedAt,
            order.PaidAt,
            order.ShippedAt,
            order.InTransitAt,
            order.DeliveredAt,
            order.CancelledAt,
            order.Items.Select(i => new SaleItemDto(i.Id, i.ListingId, i.Title, i.Price, i.ImageUrl)).ToList());
    }
    
    public async Task<SalesStatsDto> GetStatsAsync(Guid sellerId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var visible = VisibleTo(sellerId);

        var totals = await visible
            .Where(o => o.Status == OrderStatus.Delivered && o.DeliveredAt >= monthStart)
            .Select(o => o.Total)
            .ToListAsync(ct);

        var revenue = totals.Sum();
        var average = totals.Count == 0 ? 0 : Math.Round(revenue / totals.Count, 2);

        var awaiting = await visible.CountAsync(o => o.Status == OrderStatus.Placed, ct);

        return new SalesStatsDto(revenue, totals.Count, average, awaiting);
    }

    public async Task<SaleResult> ShipAsync(Guid sellerId, Guid orderId, string? trackingNumber, CancellationToken ct = default)
    {
        var order = await VisibleTo(sellerId).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null)
            return SaleResult.Fail(SaleError.NotFound, "Замовлення не знайдено.");

        if (order.DeliveryMethod == DeliveryMethod.Meetup)
            return SaleResult.Fail(SaleError.Conflict, "Для зустрічі відправлення не потрібне.");

        if (order.Status != OrderStatus.Placed)
            return SaleResult.Fail(SaleError.Conflict, "Замовлення вже не можна відправити.");

        var ttn = trackingNumber?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(ttn) || !TrackingNumberFormat.IsMatch(ttn))
            return SaleResult.Fail(SaleError.ValidationFailed, "ТТН: 8–30 символів, лише латиниця й цифри.");

        var updated = await _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.Placed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Shipped)
                .SetProperty(o => o.TrackingNumber, ttn)
                .SetProperty(o => o.ShippedAt, DateTime.UtcNow), ct);

        if (updated == 0)
            return SaleResult.Fail(SaleError.Conflict, "Замовлення вже не можна відправити.");

        var sale = await GetAsync(sellerId, orderId, ct);
        return SaleResult.Ok(sale!);
    }
    
    public async Task<SaleResult> MarkInTransitAsync(Guid sellerId, Guid orderId, CancellationToken ct = default)
    {
        var exists = await VisibleTo(sellerId).AnyAsync(o => o.Id == orderId, ct);
        if (!exists)
            return SaleResult.Fail(SaleError.NotFound, "Замовлення не знайдено.");

        var updated = await _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.Shipped)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.InTransit)
                .SetProperty(o => o.InTransitAt, DateTime.UtcNow), ct);

        if (updated == 0)
            return SaleResult.Fail(SaleError.Conflict, "Замовлення має бути у статусі «Відправлено».");

        var sale = await GetAsync(sellerId, orderId, ct);
        return SaleResult.Ok(sale!);
    }
    
    // замовлення продавця, які він має право бачити (рішення 17)
    private IQueryable<Order> VisibleTo(Guid sellerId) =>
        _db.Orders
            .AsNoTracking()
            .Where(o => o.SellerId == sellerId
                        && (o.PaymentMethod == PaymentMethod.CashOnDelivery
                            || o.PaymentStatus != PaymentStatus.Pending));

    private static string ShortName(string firstName, string lastName)
    {
        var last = lastName.Trim();
        return last.Length == 0 ? firstName.Trim() : $"{firstName.Trim()} {char.ToUpper(last[0])}.";
    }
}