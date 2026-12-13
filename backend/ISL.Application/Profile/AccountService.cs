using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Profile;

public class AccountService : IAccountService
{
    private readonly IAppDbContext _db;
    private readonly IFileStorage _storage;
    private readonly UserManager<User> _userManager;

    public AccountService(IAppDbContext db, IFileStorage storage, UserManager<User> userManager)
    {
        _db = db;
        _storage = storage;
        _userManager = userManager;
    }

    public async Task<DeleteAccountResult> DeleteAsync(Guid userId, DeleteAccountRequest request, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, ct);
        if (user is null)
            return DeleteAccountResult.Fail(DeleteAccountError.NotFound);

        if (string.IsNullOrEmpty(request.Password) || !await _userManager.CheckPasswordAsync(user, request.Password))
            return DeleteAccountResult.Fail(DeleteAccountError.ValidationFailed, "Пароль хибний.");

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);

        var now = DateTime.UtcNow;

        // спершу ховаємо оголошення, щоб їх уже не можна було замовити
        await _db.Listings
            .Where(l => l.SellerId == userId
                        && (l.Status == ListingStatus.Draft || l.Status == ListingStatus.Published))
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Status, ListingStatus.Archived)
                .SetProperty(l => l.UpdatedAt, now), ct);

        // неоплачені замовлення продавець не бачить, тому скасовуємо їх автоматично
        await _db.Orders
            .Where(o => o.SellerId == userId
                        && o.Status == OrderStatus.Placed
                        && o.PaymentStatus == PaymentStatus.Pending
                        && o.PaymentMethod != PaymentMethod.CashOnDelivery)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Cancelled)
                .SetProperty(o => o.CancelReason, CancelReason.SellerDeleted)
                .SetProperty(o => o.CancelledAt, now), ct);

        var hasActiveOrders = await _db.Orders.AnyAsync(o =>
            (o.BuyerId == userId || o.SellerId == userId)
            && (o.Status == OrderStatus.Placed
                || o.Status == OrderStatus.Shipped
                || o.Status == OrderStatus.InTransit), ct);

        // вихід без Commit відкочує всі зміни транзакції
        if (hasActiveOrders)
            return DeleteAccountResult.Fail(DeleteAccountError.Conflict,
                "Спочатку завершіть або скасуйте активні замовлення.");

        // лишилися тільки резерви щойно скасованих замовлень
        await _db.Listings
            .Where(l => l.SellerId == userId && l.Status == ListingStatus.Reserved)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Status, ListingStatus.Archived)
                .SetProperty(l => l.UpdatedAt, now), ct);

        await _db.CartItems.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await _db.Favorites.Where(f => f.UserId == userId).ExecuteDeleteAsync(ct);
        await _db.DeliveryAddresses.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
        await _db.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await _db.EmailVerificationCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);

        var avatarUrl = user.AvatarUrl;
        var email = $"deleted-{user.Id:N}@deleted.invalid";

        user.FirstName = "Видалений";
        user.LastName = "користувач";
        user.Email = email;
        user.NormalizedEmail = _userManager.NormalizeEmail(email);
        user.UserName = email;
        user.NormalizedUserName = _userManager.NormalizeName(email);
        user.EmailConfirmed = false;
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.PasswordHash = null;
        user.SecurityStamp = Guid.NewGuid().ToString();
        user.City = null;
        user.About = null;
        user.AvatarUrl = null;
        user.ShowPhone = false;
        user.ShowLastSeen = false;
        user.LastSeenAt = null;
        user.DeletedAt = now;

        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        // файл видаляємо лише після успішного збереження
        if (!string.IsNullOrEmpty(avatarUrl))
            await _storage.DeleteAsync(avatarUrl, ct);

        return DeleteAccountResult.Ok();
    }
}