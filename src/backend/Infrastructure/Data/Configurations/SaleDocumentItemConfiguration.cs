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

        // A unit price can be a kur — a lira priced in dollars is 0,0243 — so it keeps the four decimals
        // ValuationMath.RoundUnitPrice rounds it to. The line's amount stays money, (18,2).
        builder.Property(i => i.UnitPrice).HasPrecision(18, 4);

        // Same (12,3) as every other fine-gram figure: a product of a weight and a fineness, not
        // something anyone put on a scale.
        builder.Property(i => i.FineValue).HasPrecision(12, 3);

        // A fixed-cost piece earns money, so both its figures are money: (18,2), the ledger's scale.
        builder.Property(i => i.CostAmount).HasPrecision(18, 2);
        builder.Property(i => i.Profit).HasPrecision(18, 2);

        // Scale readings, so (9,2) — the jeweler's scale reads two decimals and never three.
        builder.Property(i => i.GrossWeight).HasPrecision(9, 2);
        builder.Property(i => i.NetWeight).HasPrecision(9, 2);

        // The lines of a fiş, with what the sales report reads of each on the leaf: a sale is a goods
        // line of a completed fiş, and the report sums these eight columns across every one of them.
        // Measured beside the index on SaleDocuments: 838 pages of this table for the unbounded daily
        // grouping without the INCLUDE list — product names and descriptions ride the clustered index —
        // and 291 with it. Keyed by the pair the foreign key to the fiş is made of: every read of the lines names
        // the tenant as well as the fiş, so an index on the fiş alone would leave the tenant to a lookup per line.
        builder
            .HasIndex(i => new { i.TenantId, i.SaleDocumentId })
            .IncludeProperties(i => new
            {
                i.ProductId,
                i.Kind,
                i.GoldCoinId,
                i.Purity,
                i.Quantity,
                i.LineTotal,
                i.FineValue,
                // The weight column of the purity list: a shelf piece's grams are its net weight.
                i.NetWeight,
            });

        // "Has this piece been sold, and on which fiş" — the check the POS runs before it will take a
        // barcode, and the link the product detail screen follows back.
        builder.HasIndex(i => i.ProductId).HasFilter("[ProductId] IS NOT NULL");

        // The product row is a snapshot source, not an owner: it is soft-deleted while the line that
        // sold it must still read.
        builder
            .HasOne<Product>()
            .WithMany()
            .HasForeignKey(i => new { i.TenantId, i.ProductId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<GoldCoin>().WithMany().HasForeignKey(i => i.GoldCoinId).OnDelete(DeleteBehavior.Restrict);
    }
}
