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

        // Stored as its name, matching ExchangeRate.CurrencyCode — the two columns hold the same
        // vocabulary and joining them by eye is what someone reading the table will do first.
        // Nullable: reşat, hamit and anything a shop adds are quoted by nobody.
        builder.Property(c => c.RateSymbol).HasConversion<string>().HasMaxLength(20);

        // Derived from GramWeight × Fineness — no column.
        builder.Ignore(c => c.PureGoldGrams);

        // No DisplayOrder index: the catalog is a handful of rows, a scan sorts it fine (same call
        // as CategoryConfiguration).
    }
}
