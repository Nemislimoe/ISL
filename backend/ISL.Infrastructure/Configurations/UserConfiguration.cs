using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISL.Infrastructure.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.FirstName).IsRequired().HasMaxLength(100);
        builder.Property(u => u.LastName).IsRequired().HasMaxLength(100);
        builder.Property(u => u.City).HasMaxLength(100);
        builder.Property(u => u.About).HasMaxLength(1000);
        builder.Property(u => u.AvatarUrl).HasMaxLength(500);

        // +380XXXXXXXXX = 13 символів
        builder.Property(u => u.PhoneNumber).HasMaxLength(13);
        builder.HasIndex(u => u.PhoneNumber).IsUnique();
    }
}