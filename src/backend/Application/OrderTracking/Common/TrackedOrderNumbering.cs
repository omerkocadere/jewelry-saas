namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The tenant's order numbers: 1, 2, 3 … across both channels, never the same twice.
/// </summary>
/// <remarks>
/// Its own counter table rather than <c>MAX(Number) + 1</c> — two people saving an order in the same second, or a save
/// racing the web-shop sync, would both read the same maximum. One <c>MERGE … WITH (HOLDLOCK)</c> reserves a whole run at
/// once, so a sync bringing in forty web orders takes one round trip, not forty. The pattern is
/// <c>SaleDocumentNumbering</c>'s.
/// </remarks>
public static class TrackedOrderNumbering
{
    /// <summary>The first of <paramref name="count"/> consecutive numbers, reserved for this tenant.</summary>
    public static async Task<int> ReserveAsync(
        IApplicationDbContext context,
        int tenantId,
        int count,
        CancellationToken cancellationToken
    )
    {
        // EF Core cannot compose over MERGE+OUTPUT (non-composable raw SQL). ToListAsync executes the statement as-is;
        // Single() picks the one returned row.
        var rows = await context
            .Database.SqlQuery<int>(
                $"""
                MERGE TrackedOrderCounters WITH (HOLDLOCK) AS t
                USING (VALUES ({tenantId})) AS s (TenantId)
                ON    t.TenantId = s.TenantId
                WHEN MATCHED     THEN UPDATE SET LastNumber = LastNumber + {count}
                WHEN NOT MATCHED THEN INSERT (TenantId, LastNumber) VALUES ({tenantId}, {count})
                OUTPUT INSERTED.LastNumber;
                """
            )
            .ToListAsync(cancellationToken);

        return rows.Single() - count + 1;
    }
}
