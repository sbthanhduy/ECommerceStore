using Core.Entities;
using Core.Entities.OrderAggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Config;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.OwnsOne(x => x.ShippingAddress, o => o.WithOwner());
        builder.OwnsOne(x => x.PaymentSummary, o =>
        {
            o.WithOwner();
            o.Property(p => p.Last4).HasMaxLength(4);
        });
        builder.Property(x => x.Status).HasConversion(
            o => o.ToString(),
            o => (OrderStatus)Enum.Parse(typeof(OrderStatus), o)
        );
        // Cancelling and shipping (or two refunds) at the same moment must not both succeed
        builder.Property(x => x.Status).IsConcurrencyToken();
        builder.Property(x => x.RefundedAmount).HasColumnType("decimal(18,2)").IsConcurrencyToken();
        builder.Property(x => x.BuyerEmail).HasMaxLength(256);
        builder.Property(x => x.PaymentIntentId).HasMaxLength(255);
        // Orders are records of what was sold: they stay when an account or delivery method goes
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(x => x.DeliveryMethod).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.PayBefore);
        builder.HasIndex(x => x.OrderDate);
        // A double click must not create two orders for one payment
        builder.HasIndex(x => x.PaymentIntentId).IsUnique().HasFilter("[PayBefore] IS NOT NULL");
        builder.Property(x => x.Carrier).HasMaxLength(50);
        builder.Property(x => x.TrackingNumber).HasMaxLength(100);
        builder.Property(x => x.Subtotal).HasColumnType("decimal(18,2)");
        builder.Property(x => x.Discount).HasColumnType("decimal(18,2)");
        builder.Property(x => x.ShippingPrice).HasColumnType("decimal(18,2)");
        builder.Property(x => x.Currency).HasMaxLength(3);
        builder.Property(x => x.TaxAmount).HasColumnType("decimal(18,2)");
        builder.Property(x => x.TaxPercent).HasColumnType("decimal(5,2)");
        builder.Property(x => x.TaxName).HasMaxLength(20);
        builder.HasMany(x => x.OrderItems).WithOne().OnDelete(DeleteBehavior.Cascade);
    }
}
