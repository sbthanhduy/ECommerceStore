using Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Config;

public class ProductMediaConfiguration : IEntityTypeConfiguration<ProductMedia>
{
    public void Configure(EntityTypeBuilder<ProductMedia> builder)
    {
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        builder.Property(x => x.Caption).HasMaxLength(200);
        builder.Property(x => x.Colour).HasMaxLength(50);
        // The file still has to be deleted when its product is gone
        builder.HasOne<Product>().WithMany(x => x.Media).HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(x => new { x.ProductId, x.Position });
        builder.HasIndex(x => x.DeleteAfter);
    }
}
