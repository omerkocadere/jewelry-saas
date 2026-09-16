using KuyumSmart.Domain.Valuables;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class GoldCoinConfiguration : IEntityTypeConfiguration<GoldCoin>
{
    public void Configure(EntityTypeBuilder<GoldCoin> builder)
    {
        // Code is the seeder's sync key and drives the i18n key (GoldCoin.{Code}.Name), so it has to
        // stay unique and stable. Global table — coins are mint specifications, not tenant data.
        builder.Property(c => c.Code).HasMaxLength(30);
        builder.HasIndex(c => c.Code).IsUnique();

        // precision(9,4), NOT the usual (9,2): these are minted specifications, not scale readings.
        // A çeyrek is 1.7540 g — rounding it to 1.75 misprices every coin tender by ~0.2%.
        builder.Property(c => c.GramWeight).HasPrecision(9, 4);

        // precision(6,4): millesimal fineness as a coefficient — 0.9160.
        builder.Property(c => c.Fineness).HasPrecision(6, 4);

        builder.Property(c => c.DisplayOrder).HasDefaultValue(0);
        // No HasDefaultValue(true): on a bool, EF takes the CLR default (false) as the sentinel and
        // then omits false from the INSERT, so a row could never be created inactive. The C#
        // initializer carries the default instead — same rule as TenantSettings.AllowPublicProducts.

        // precision(9,3): the market's has figure for one piece — 1.605 for a çeyrek, 33.049 for a
        // beşibirlik. Three decimals is the module's has precision, and the boards quote no finer.
        // A column, not GramWeight × Fineness: the assay (1.606664) is not what the market settles.
        builder.Property(c => c.PureGoldGrams).HasPrecision(9, 3);

        // No DisplayOrder index: the catalog is a handful of rows, a scan sorts it fine (same call
        // as CategoryConfiguration).
    }
}
