using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ISL.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<CartItem> CartItems { get; }
    DatabaseFacade Database { get; }
    DbSet<DeliveryAddress> DeliveryAddresses { get; }
    DbSet<EmailVerificationCode> EmailVerificationCodes { get; }
    DbSet<PasswordResetCode> PasswordResetCodes { get; }
    DbSet<Favorite> Favorites { get; }
    DbSet<Listing> Listings { get; }
    DbSet<ListingImage> ListingImages { get; }
    DbSet<OrderItem> OrderItems { get; }
    DbSet<Order> Orders { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<User> Users { get; }
    DbSet<Review> Reviews { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}