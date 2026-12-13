using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISL.Infrastructure.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.Number)
            .HasDefaultValueSql("nextval('\"OrderNumbers\"')")
            .ValueGeneratedOnAdd();

        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.PaymentStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.DeliveryMethod).HasConversion<string>().HasMaxLength(20);

        builder.Property(o => o.Total).HasPrecision(14, 2);

        builder.Property(o => o.ContactFirstName).IsRequired().HasMaxLength(100);
        builder.Property(o => o.ContactLastName).IsRequired().HasMaxLength(100);
        builder.Property(o => o.ContactPhone).IsRequired().HasMaxLength(13);
        builder.Property(o => o.ContactEmail).IsRequired().HasMaxLength(256);

        builder.Property(o => o.DeliveryCity).HasMaxLength(100);
        builder.Property(o => o.DeliveryDetails).HasMaxLength(200);
        builder.Property(o => o.TrackingNumber).HasMaxLength(50);

        builder.Property(o => o.CancelReason).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.CancelComment).HasMaxLength(500);

        builder.HasOne(o => o.Buyer)
            .WithMany()
            .HasForeignKey(o => o.BuyerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(o => o.Seller)
            .WithMany()
            .HasForeignKey(o => o.SellerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => o.Number).IsUnique();
        builder.HasIndex(o => o.BuyerId);
        builder.HasIndex(o => o.SellerId);
    }
}