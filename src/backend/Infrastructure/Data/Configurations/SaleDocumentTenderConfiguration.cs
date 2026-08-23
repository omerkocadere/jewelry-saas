using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SaleDocumentTenderConfiguration : IEntityTypeConfiguration<SaleDocumentTender>
{
    public void Configure(EntityTypeBuilder<SaleDocumentTender> builder)
    {
        builder.Ignore(t => t.Asset);

        builder.Property(t => t.Quantity).HasPrecision(18, 2);
        builder.Property(t => t.UnitPrice).HasPrecision(18, 2);
        builder.Property(t => t.LineAmount).HasPrecision(18, 2);
        builder.Property(t => t.NetAmount).HasPrecision(18, 2);
        builder.Property(t => t.PureGoldGrams).HasPrecision(12, 3);

        // A gram rate runs to four figures before the point and needs the room; a currency rate needs
        // the decimals. (18,4) covers both without a second column.
        builder.Property(t => t.RateUsed).HasPrecision(18, 4);

        builder.Property(t => t.CommissionRate).HasPrecision(6, 2);
        builder.Property(t => t.Description).HasMaxLength(500);

        // The day's takings split by instrument — "şu kadar nakit oluştu, şu kadar banka havalesi".
        builder.HasIndex(t => new { t.SaleDocumentId, t.TenderKind });

        builder.HasOne<GoldCoin>().WithMany().HasForeignKey(t => t.GoldCoinId).OnDelete(DeleteBehavior.Restrict);

        // An account is closed, never deleted while transfers name it.
        builder.HasOne<BankAccount>().WithMany().HasForeignKey(t => t.BankAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
