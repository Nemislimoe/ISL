using System.Text.RegularExpressions;
using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using ISL.Application.Reviews;

namespace ISL.Application.Orders;

public class OrderService : IOrderService
{
    private const int MaxPageSize = 50;

    private static readonly Regex PhoneRegex = new(@"^\+380\d{9}$", RegexOptions.Compiled);

    private readonly IAppDbContext _db;

    public OrderService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<CheckoutResult> CheckoutAsync(Guid buyerId, CheckoutRequest request, CancellationToken ct = default)
    {
        var errors = ValidateRequest(request);
        if (errors.Count > 0)
            return CheckoutResult.Fail(OrderError.ValidationFailed, errors);

        var ids = request.CartItemIds.Distinct().ToList();

        var cartItems = await _db.CartItems
            .Include(c => c.Listing).ThenInclude(l => l.Images)
            .Include(c => c.Listing).ThenInclude(l => l.Seller)
            .Where(c => c.UserId == buyerId && ids.Contains(c.Id))
            .ToListAsync(ct);

        if (cartItems.Count != ids.Count)
            return CheckoutResult.Fail(OrderError.NotFound);

        var unavailable = cartItems
            .Where(c => c.Listing.Status != ListingStatus.Published)
            .Select(c => $"Товар «{c.Listing.Title}» недоступний.")
            .ToList();
        if (unavailable.Count > 0)
            return CheckoutResult.Fail(OrderError.Conflict, unavailable);

        errors = ValidateItems(cartItems, request);
        if (errors.Count > 0)
            return CheckoutResult.Fail(OrderError.ValidationFailed, errors);

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        var now = DateTime.UtcNow;

        // атомарне резервування: другий покупець отримає 0 оновлених рядків
        foreach (var item in cartItems)
        {
            var reserved = await _db.Listings
                .Where(l => l.Id == item.ListingId && l.Status == ListingStatus.Published)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(l => l.Status, ListingStatus.Reserved)
                    .SetProperty(l => l.UpdatedAt, now), ct);

            if (reserved == 0)
                return CheckoutResult.Fail(OrderError.Conflict,
                    [$"Товар «{item.Listing.Title}» уже недоступний."]);
        }

        var isMeetup = request.DeliveryMethod == DeliveryMethod.Meetup;
        var orders = new List<(Order Order, string SellerName)>();

        foreach (var group in cartItems.GroupBy(c => c.Listing.SellerId))
        {
            var seller = group.First().Listing.Seller;

            var order = new Order
            {
                Id = Guid.NewGuid(),
                BuyerId = buyerId,
                SellerId = group.Key,
                Status = OrderStatus.Placed,
                PaymentStatus = PaymentStatus.Pending,
                PaymentMethod = request.PaymentMethod,
                DeliveryMethod = request.DeliveryMethod,
                Total = group.Sum(c => c.Listing.Price!.Value),
                ContactFirstName = request.ContactFirstName.Trim(),
                ContactLastName = request.ContactLastName.Trim(),
                ContactPhone = request.ContactPhone.Trim(),
                ContactEmail = request.ContactEmail.Trim(),
                DeliveryCity = isMeetup ? null : request.City!.Trim(),
                DeliveryDetails = isMeetup ? null : request.Details!.Trim(),
                PlacedAt = now,
                Items = group.Select(c => new OrderItem
                {
                    Id = Guid.NewGuid(),
                    ListingId = c.ListingId,
                    Title = c.Listing.Title,
                    Price = c.Listing.Price,
                    ImageUrl = c.Listing.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault()
                }).ToList()
            };

            _db.Orders.Add(order);
            orders.Add((order, $"{seller.FirstName} {seller.LastName}"));
        }

        _db.CartItems.RemoveRange(cartItems);

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return CheckoutResult.Ok(orders.Select(o => ToDto(o.Order, o.SellerName)).ToList());
    }

    public async Task<OrderResult> PayAsync(Guid buyerId, Guid orderId, CancellationToken ct = default)
    {
        var exists = await _db.Orders.AnyAsync(o => o.Id == orderId && o.BuyerId == buyerId, ct);
        if (!exists)
            return OrderResult.Fail(OrderError.NotFound);

        var now = DateTime.UtcNow;

        // емуляція: картки не приймаємо, успіх гарантований
        // умова в самому UPDATE захищає від гонитви зі скасуванням і повторною оплатою
        var updated = await _db.Orders
            .Where(o => o.Id == orderId
                        && o.BuyerId == buyerId
                        && o.Status == OrderStatus.Placed
                        && o.PaymentStatus == PaymentStatus.Pending
                        && o.PaymentMethod != PaymentMethod.CashOnDelivery)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.PaymentStatus, PaymentStatus.Paid)
                .SetProperty(o => o.PaidAt, now), ct);

        if (updated == 0)
            return OrderResult.Fail(OrderError.Conflict, ["Це замовлення не потребує оплати або вже оплачене."]);

        var paid = await GetMineAsync(buyerId, orderId, ct);
        return OrderResult.Ok(paid!);
    }

    public async Task<OrderResult> CancelAsync(Guid buyerId, Guid orderId, CancelOrderRequest request, CancellationToken ct = default)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.BuyerId == buyerId, ct);

        if (order is null)
            return OrderResult.Fail(OrderError.NotFound);

        var errors = new List<string>();

        if (request.Reason is null or CancelReason.SellerDeleted || !Enum.IsDefined(request.Reason.Value))
            errors.Add("Вкажіть причину скасування.");

        var comment = request.Comment?.Trim();
        if (comment is { Length: > 500 })
            errors.Add("Коментар має бути не довшим за 500 символів.");

        if (errors.Count > 0)
            return OrderResult.Fail(OrderError.ValidationFailed, errors);

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        var now = DateTime.UtcNow;
        var reason = request.Reason;
        var savedComment = string.IsNullOrEmpty(comment) ? null : comment;

        // скасовуємо лише якщо замовлення досі Placed (продавець міг щойно відправити)
        var updated = await _db.Orders
            .Where(o => o.Id == orderId && o.BuyerId == buyerId && o.Status == OrderStatus.Placed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Cancelled)
                .SetProperty(o => o.CancelledAt, now)
                .SetProperty(o => o.CancelReason, reason)
                .SetProperty(o => o.CancelComment, savedComment), ct);

        if (updated == 0)
            return OrderResult.Fail(OrderError.Conflict, ["Скасувати можна лише замовлення, яке ще не відправлено."]);

        // рядок уже заблокований транзакцією, тому стан оплати тут актуальний
        await _db.Orders
            .Where(o => o.Id == orderId && o.PaymentStatus == PaymentStatus.Paid)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.PaymentStatus, PaymentStatus.Refunded), ct);

        // оголошення знову доступні, але лише ті, що досі зарезервовані цим замовленням
        var listingIds = order.Items.Select(i => i.ListingId).ToList();
        await _db.Listings
            .Where(l => listingIds.Contains(l.Id) && l.Status == ListingStatus.Reserved)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Status, ListingStatus.Published)
                .SetProperty(l => l.UpdatedAt, now), ct);

        await transaction.CommitAsync(ct);

        var cancelled = await GetMineAsync(buyerId, orderId, ct);
        return OrderResult.Ok(cancelled!);
    }

    public async Task<OrderResult> ConfirmAsync(Guid buyerId, Guid orderId, CancellationToken ct = default)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.BuyerId == buyerId, ct);

        if (order is null)
            return OrderResult.Fail(OrderError.NotFound);

        var isMeetup = order.DeliveryMethod == DeliveryMethod.Meetup;
        var canConfirm = order.Status is OrderStatus.Shipped or OrderStatus.InTransit
                         || (isMeetup && order.Status == OrderStatus.Placed);
        if (!canConfirm)
            return OrderResult.Fail(OrderError.Conflict, ["Підтвердити отримання можна лише для відправленого замовлення."]);

        var isCashOnDelivery = order.PaymentMethod == PaymentMethod.CashOnDelivery;
        if (!isCashOnDelivery && order.PaymentStatus != PaymentStatus.Paid)
            return OrderResult.Fail(OrderError.Conflict, ["Спочатку оплатіть замовлення."]);

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        var now = DateTime.UtcNow;

        // умова статусу захищає від гонитви зі скасуванням, «передано перевізнику» і повторним підтвердженням
        var updated = await _db.Orders
            .Where(o => o.Id == orderId
                        && o.BuyerId == buyerId
                        && (o.Status == OrderStatus.Shipped
                            || o.Status == OrderStatus.InTransit
                            || (o.Status == OrderStatus.Placed && o.DeliveryMethod == DeliveryMethod.Meetup)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Delivered)
                .SetProperty(o => o.DeliveredAt, now), ct);

        if (updated == 0)
            return OrderResult.Fail(OrderError.Conflict, ["Підтвердити отримання вже неможливо."]);

        // післяплата: гроші передано при отриманні
        if (isCashOnDelivery)
        {
            await _db.Orders
                .Where(o => o.Id == orderId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.PaymentStatus, PaymentStatus.Paid)
                    .SetProperty(o => o.PaidAt, now), ct);
        }

        var listingIds = order.Items.Select(i => i.ListingId).ToList();
        await _db.Listings
            .Where(l => listingIds.Contains(l.Id) && l.Status == ListingStatus.Reserved)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Status, ListingStatus.Sold)
                .SetProperty(l => l.UpdatedAt, now), ct);

        await transaction.CommitAsync(ct);

        var confirmed = await GetMineAsync(buyerId, orderId, ct);
        return OrderResult.Ok(confirmed!);
    }

    public async Task<OrdersPageDto> GetMineListAsync(Guid buyerId, OrderTab tab, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var mine = _db.Orders.AsNoTracking().Where(o => o.BuyerId == buyerId);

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

        var items = await query
            .OrderByDescending(o => o.PlacedAt)
            .ThenBy(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderListItemDto(
                o.Id,
                o.Number,
                o.SellerId,
                o.Seller.FirstName + " " + o.Seller.LastName,
                o.Status,
                o.PaymentStatus,
                o.PaymentMethod,
                o.Total,
                o.PlacedAt,
                o.Items.Select(i => new OrderItemDto(i.Id, i.ListingId, i.Title, i.Price, i.ImageUrl)).ToList()))
            .ToListAsync(ct);

        return new OrdersPageDto(items, total, page, pageSize, counts);
    }

    public async Task<OrderDto?> GetMineAsync(Guid buyerId, Guid orderId, CancellationToken ct = default)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Seller)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.BuyerId == buyerId, ct);

        if (order is null)
            return null;

        var review = await _db.Reviews
            .AsNoTracking()
            .Where(r => r.OrderId == orderId)
            .Select(r => new ReviewDto(r.Id, r.Rating, r.Comment, r.CreatedAt))
            .FirstOrDefaultAsync(ct);

        var canReview = order.Status == OrderStatus.Delivered
                        && order.Seller.DeletedAt == null
                        && review is null;

        return ToDto(order, $"{order.Seller.FirstName} {order.Seller.LastName}") with
        {
            CanReview = canReview,
            Review = review
        };
    }

    private static List<string> ValidateRequest(CheckoutRequest request)
    {
        var errors = new List<string>();

        if (!request.AcceptTerms)
            errors.Add("Потрібна згода з умовами.");

        if (request.CartItemIds is null || request.CartItemIds.Count == 0)
            errors.Add("Оберіть хоча б один товар.");

        if (!Enum.IsDefined(request.DeliveryMethod))
            errors.Add("Невірний спосіб доставки.");

        if (!Enum.IsDefined(request.PaymentMethod))
            errors.Add("Невірний спосіб оплати.");

        var first = request.ContactFirstName?.Trim() ?? "";
        if (first.Length == 0 || first.Length > 100)
            errors.Add("Ім'я обов'язкове, до 100 символів.");

        var last = request.ContactLastName?.Trim() ?? "";
        if (last.Length == 0 || last.Length > 100)
            errors.Add("Прізвище обов'язкове, до 100 символів.");

        if (!PhoneRegex.IsMatch(request.ContactPhone?.Trim() ?? ""))
            errors.Add("Телефон має бути у форматі +380XXXXXXXXX.");

        var email = request.ContactEmail?.Trim() ?? "";
        if (email.Length == 0 || email.Length > 256 || !email.Contains('@'))
            errors.Add("Вкажіть коректний email.");

        if (request.DeliveryMethod is DeliveryMethod.Branch or DeliveryMethod.Courier)
        {
            var city = request.City?.Trim() ?? "";
            if (city.Length == 0 || city.Length > 100)
                errors.Add("Місто обов'язкове, до 100 символів.");

            var details = request.Details?.Trim() ?? "";
            if (details.Length == 0 || details.Length > 200)
                errors.Add("Відділення або вулиця обов'язкові, до 200 символів.");
        }

        return errors;
    }

    private static List<string> ValidateItems(List<CartItem> items, CheckoutRequest request)
    {
        var errors = new List<string>();

        foreach (var item in items.Where(c => c.Listing.Price is null))
            errors.Add($"Ціну товару «{item.Listing.Title}» потрібно узгодити з продавцем.");

        if (request.DeliveryMethod is DeliveryMethod.Branch or DeliveryMethod.Courier
            && items.Any(c => !c.Listing.DeliveryAvailable))
            errors.Add("Не всі товари підтримують доставку.");

        if (request.PaymentMethod == PaymentMethod.SafeDeal
            && items.Any(c => !c.Listing.SafeDealAvailable))
            errors.Add("Не всі товари підтримують безпечну угоду.");

        return errors;
    }

    private static OrderDto ToDto(Order o, string sellerName) => new(
        o.Id,
        o.Number,
        o.SellerId,
        sellerName,
        o.Status,
        o.PaymentStatus,
        o.PaymentMethod,
        o.DeliveryMethod,
        o.Total,
        o.DeliveryCity,
        o.DeliveryDetails,
        o.TrackingNumber,
        o.CancelReason,
        o.CancelComment,
        o.PlacedAt,
        o.PaidAt,
        o.ShippedAt,
        o.InTransitAt,
        o.DeliveredAt,
        o.CancelledAt,
        o.Items.Select(i => new OrderItemDto(i.Id, i.ListingId, i.Title, i.Price, i.ImageUrl)).ToList());
}