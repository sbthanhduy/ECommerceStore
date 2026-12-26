using Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Config;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(x => x.Price).HasColumnType("decimal(18,2)");
        builder.Property(x => x.SalePrice).HasColumnType("decimal(18,2)");
        builder.Ignore(x => x.HasSalePriceAboveRegular);
        // SQL Server can only index text with a maximum length
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Brand).HasMaxLength(100);
        builder.Property(x => x.Type).HasMaxLength(100);
        builder.HasIndex(x => x.Name);
        builder.HasIndex(x => x.Brand);
        builder.HasIndex(x => x.Type);
        // Two orders paid at the same moment must not overwrite each other's stock change
        builder.Property(x => x.QuantityInStock).IsConcurrencyToken();
        builder.HasMany(x => x.Variants).WithOne().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        // Price and stock depend on them, so a product is never loaded without its variants
        builder.Navigation(x => x.Variants).AutoInclude();
    }
}
