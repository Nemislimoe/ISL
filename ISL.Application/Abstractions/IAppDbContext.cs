using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<EmailVerificationCode> EmailVerificationCodes { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<User> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}