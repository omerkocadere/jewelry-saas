using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>Hands out the next fiş number for a tenant and year.</summary>
internal static class SaleDocumentNumbering
{
    /// <summary>
    /// Atomically bumps (or creates) the tenant's counter for <paramref name="year"/> and returns the
    /// number to print.
    /// </summary>
    /// <remarks>
    /// <para><c>MERGE … WITH (HOLDLOCK)</c>, the same statement <c>ProductCodeCounter</c> uses: it
    /// takes a serializable range lock, so two sellers completing a fiş in the same second cannot
    /// both read "not matched" and race to insert the first row. <c>MAX(DocumentNo) + 1</c> would
    /// hand them both the same number, and the customer copies would agree with each other and with
    /// nothing else.</para>
    ///
    /// <para>The sequence is burned whether or not the transaction commits. A gap in fiş numbers is a
    /// question a jeweler can answer; a duplicate is not.</para>
    /// </remarks>
    public static async Task<string> NextAsync(
        IApplicationDbContext context,
        int tenantId,
        int year,
        CancellationToken cancellationToken
    )
    {
        // EF Core cannot compose over MERGE+OUTPUT (non-composable raw SQL). ToListAsync executes the
        // statement as-is; Single() picks the one returned row.
        var rows = await context
            .Database.SqlQuery<int>(
                $"""
                MERGE SaleDocumentCounters WITH (HOLDLOCK) AS t
                USING (VALUES ({tenantId}, {year})) AS s (TenantId, Year)
                ON    t.TenantId = s.TenantId AND t.Year = s.Year
                WHEN MATCHED     THEN UPDATE SET LastSequence = LastSequence + 1
                WHEN NOT MATCHED THEN INSERT (TenantId, Year, LastSequence) VALUES ({tenantId}, {year}, 1)
                OUTPUT INSERTED.LastSequence;
                """
            )
            .ToListAsync(cancellationToken);

        return SaleDocumentNumber.For(year, rows.Single());
    }
}
