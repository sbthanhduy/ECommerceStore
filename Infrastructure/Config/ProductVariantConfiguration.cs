using Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Config;

public class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.Ignore(x => x.Name);
        builder.Property(x => x.Size).HasMaxLength(50);
        builder.Property(x => x.Colour).HasMaxLength(50);
        builder.Property(x => x.Price).HasColumnType("decimal(18,2)");
        builder.Property(x => x.SalePrice).HasColumnType("decimal(18,2)");
        builder.Property(x => x.QuantityInStock).IsConcurrencyToken();
        builder.HasIndex(x => new { x.ProductId, x.Size, x.Colour }).IsUnique();
    }
}
