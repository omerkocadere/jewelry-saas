using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.Common;

/// <summary>What narrows a fiş list — implemented by both the paged query and the export.</summary>
/// <remarks>
/// The export must select exactly what the screen selects, or the jeweler filters a list, exports it,
/// and gets a different set of rows than the one they were looking at.
/// </remarks>
internal interface ISaleFilter
{
    int? VaultId { get; }
    int? CustomerId { get; }
    SaleDocumentKind? Kind { get; }
    SaleDocumentStatus? Status { get; }
    DateTimeOffset? From { get; }
    DateTimeOffset? To { get; }
}

internal static class SaleFilters
{
    /// <param name="reachableVaultIds">
    /// The drawers the caller may see. Applied here rather than left to each caller because the tenant
    /// filter does not narrow to a drawer: forget it and a seller reads every branch's takings.
    /// </param>
    public static IQueryable<SaleDocument> ApplySaleFilters(
        this IQueryable<SaleDocument> query,
        ISaleFilter filter,
        IReadOnlyCollection<int> reachableVaultIds
    ) =>
        query
            .Where(d => reachableVaultIds.Contains(d.VaultId))
            .WhereIf(filter.VaultId, d => d.VaultId == filter.VaultId!.Value)
            .WhereIf(filter.CustomerId, d => d.CustomerId == filter.CustomerId!.Value)
            .WhereIf(filter.Kind, d => d.Kind == filter.Kind!.Value)
            .WhereIf(filter.Status, d => d.Status == filter.Status!.Value)
            .WhereIf(filter.From, d => d.OccurredAt >= filter.From!.Value)
            // Exclusive upper bound over a full day: the client sends midnight, and a fiş at 14:00 on
            // the last day of the range belongs in it.
            .WhereIf(filter.To, d => d.OccurredAt < filter.To!.Value.AddDays(1));
}
