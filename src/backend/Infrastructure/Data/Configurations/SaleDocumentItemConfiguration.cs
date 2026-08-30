using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SaleDocumentItemConfiguration : IEntityTypeConfiguration<SaleDocumentItem>
{
    public void Configure(EntityTypeBuilder<SaleDocumentItem> builder)
    {
        builder.Ignore(i => i.Asset);

        builder.Property(i => i.ProductCode).HasMaxLength(ProductCodeRules.MaxLength);
        builder.Property(i => i.ProductName).HasMaxLength(200);
        builder.Property(i => i.Description).HasMaxLength(500);
        builder.Property(i => i.PureGoldGrams).HasPrecision(12, 3);

        // Same (12,3) as every other fine-gram figure: a product of a weight and a rate, not something
        // anyone put on a scale.
        builder.Property(i => i.CostPureGoldGrams).HasPrecision(12, 3);
        builder.Property(i => i.TargetPureGoldGrams).HasPrecision(12, 3);
        builder.Property(i => i.RealizedPureGoldGrams).HasPrecision(12, 3);
        builder.Property(i => i.ProfitPureGoldGrams).HasPrecision(12, 3);

        // Scale readings, so (9,2) — the jeweler's scale reads two decimals and never three.
        builder.Property(i => i.GrossWeight).HasPrecision(9, 2);
        builder.Property(i => i.NetWeight).HasPrecision(9, 2);

        // "Has this piece been sold, and on which fiş" — the check the POS runs before it will take a
        // barcode, and the link the product detail screen follows back.
        builder.HasIndex(i => i.ProductId).HasFilter("[ProductId] IS NOT NULL");

        // The product row is a snapshot source, not an owner: it is soft-deleted while the line that
        // sold it must still read.
        builder.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<GoldCoin>().WithMany().HasForeignKey(i => i.GoldCoinId).OnDelete(DeleteBehavior.Restrict);
    }
}
