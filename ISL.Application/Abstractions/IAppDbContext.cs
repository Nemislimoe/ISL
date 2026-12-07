using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<DeliveryAddress> DeliveryAddresses { get; }
    DbSet<EmailVerificationCode> EmailVerificationCodes { get; }
    DbSet<Favorite> Favorites { get; }
    DbSet<Listing> Listings { get; }
    DbSet<ListingImage> ListingImages { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<User> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}