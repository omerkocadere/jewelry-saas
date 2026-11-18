using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class SaleDocumentTenderConfiguration : IEntityTypeConfiguration<SaleDocumentTender>
{
    public void Configure(EntityTypeBuilder<SaleDocumentTender> builder)
    {
        builder.Ignore(t => t.Asset);
        builder.Property(t => t.PureGoldGrams).HasPrecision(12, 3);

        // A gram rate runs to four figures before the point and needs the room; a currency rate needs
        // the decimals. (18,4) covers both without a second column.
        builder.Property(t => t.RateUsed).HasPrecision(18, 4);

        // A unit price can be a kur — a lira priced in dollars is 0,0243 — so it keeps the four decimals
        // ValuationMath.RoundUnitPrice rounds it to. The line's amount stays money, (18,2).
        builder.Property(t => t.UnitPrice).HasPrecision(18, 4);

        builder.Property(t => t.CommissionRate).HasPrecision(6, 2);

        // Money, so (18,2) — this one is read off a screen and negotiated against.
        builder.Property(t => t.StandardAmount).HasPrecision(18, 2);

        // What actually landed, in the fiş's own metal. (12,3) like every other fine-gram figure.
        builder.Property(t => t.FineValue).HasPrecision(12, 3);
        builder.Property(t => t.Description).HasMaxLength(500);

        // The day's takings split by instrument — "şu kadar nakit oluştu, şu kadar banka havalesi". Led by the
        // pair the foreign key to the fiş is made of, which every read of the tenders names.
        builder.HasIndex(t => new
        {
            t.TenantId,
            t.SaleDocumentId,
            t.TenderKind,
        });

        builder.HasOne<GoldCoin>().WithMany().HasForeignKey(t => t.GoldCoinId).OnDelete(DeleteBehavior.Restrict);

        // Where this line's money landed, when it did not land in the drawer the fiş was rung on: a
        // vault of kind Bank. The kind is not expressible as a foreign key, so the command checks it.
        // An account is closed, never deleted while documents name it.
        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(t => new { t.TenantId, t.SettlementVaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
