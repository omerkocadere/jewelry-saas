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
    /// <para><b>Called inside the caller's transaction, so the number lives and dies with it.</b> A
    /// fiş that fails — an insufficient drawer balance, a lost concurrency race — rolls the counter
    /// back with everything else and leaves no gap, and the seller's retry gets the same number. That
    /// is the behaviour a Turkish counter wants: a jeweler asked about a missing fiş number has to
    /// answer for it, and "the software took it and threw it away" is not an answer. This docblock
    /// used to claim the opposite ("burned whether or not the transaction commits"), which is worth
    /// knowing if you are reading old reasoning that was built on it.</para>
    ///
    /// <para><b>The price is the lock's lifetime, and it is deliberate.</b> The range lock is held
    /// until <c>WriteAsync</c> commits — past the document insert, every drawer movement and the
    /// ledger entry — so a tenant's fiş completions serialise on this row. That is a few short
    /// transactions deep at one tenant's counter, and it is what buys gapless numbering. Moving the
    /// call outside the transaction would release the lock immediately and reintroduce the gaps.</para>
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
