using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.ModelConfiguration;

/// <summary>
/// The shared shape of every table that holds a <c>ValuableRef</c> as columns.
/// </summary>
internal static class ValuableColumnConventions
{
    /// <summary>
    /// One row per valuable per parent — a drawer's balance, a count sheet's line, a transfer's item.
    /// </summary>
    /// <remarks>
    /// <para><b><c>HasFilter(null)</c> is load-bearing.</b> EF's SQL Server provider adds
    /// <c>WHERE &lt;col&gt; IS NOT NULL</c> to a unique index over nullable columns by default — and
    /// every row here leaves at least two of the three discriminators null (cash sets only
    /// <c>Currency</c>, scrap only <c>Purity</c>, a coin only <c>GoldCoinId</c>), so that filter
    /// matches nothing and the index constrains nothing at all. Suppressing it gives SQL Server's own
    /// rule, which treats NULLs as equal: two <c>CASH:TRY</c> rows collide, which is the point.</para>
    ///
    /// <para>Written once because that is a silent failure — the index exists, the plan uses it, and
    /// nothing says the uniqueness it promises was never enforced. Three tables spelled it out and the
    /// fourth is the one that would forget.</para>
    ///
    /// <para>Named by column, so the index name matches what the per-property overload produced and no
    /// migration is needed to adopt this.</para>
    /// </remarks>
    public static EntityTypeBuilder<T> HasUniqueValuablePerParent<T>(
        this EntityTypeBuilder<T> builder,
        string parentIdColumn
    )
        where T : class
    {
        builder
            .HasIndex(parentIdColumn, "Kind", "Currency", "Purity", "GoldCoinId")
            .IsUnique()
            .HasFilter(null);

        return builder;
    }
}
