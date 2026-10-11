using KuyumSmart.Domain.StockPurchases;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class StockPurchaseLineConfiguration : IEntityTypeConfiguration<StockPurchaseLine>
{
    public void Configure(EntityTypeBuilder<StockPurchaseLine> builder)
    {
        builder.Ignore(l => l.Asset);

        builder.Property(l => l.Description).HasMaxLength(500);

        // A scale reading, so (9,2) — the jeweler's scale reads two decimals and never three.
        builder.Property(l => l.Grams).HasPrecision(9, 2);

        // A rate, at the (18,4) every rate here is stored at: milyem needs its third decimal, and a
        // lira labour quoted in fractions of a kuruş keeps them.
        builder.Property(l => l.LabourRate).HasPrecision(18, 4);

        // Same (12,3) as every other fine-gram figure: a product of a weight and a fineness.
        builder.Property(l => l.FineGrams).HasPrecision(12, 3);

        // (18,3), because this one column holds either fine grams or money depending on the unit the
        // labour was quoted in — the same reason SaleDocument.CurrentAccountUnitAmount is written so.
        builder.Property(l => l.LabourAmount).HasPrecision(18, 3);
    }
}
