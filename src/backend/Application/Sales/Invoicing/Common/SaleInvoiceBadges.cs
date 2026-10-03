using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>
/// What each screen that shows a sale is told about its invoice — the fiş, the fiş list and the customer's ledger read
/// it from here, so all three say the same of one fiş.
/// </summary>
/// <remarks>
/// <para>Serves <see cref="ITenantScoped"/> reads: the rows are the session's shop's, through the tenant filter.</para>
/// <para><b>The drawer decides here too.</b> A customer's ledger lists every fiş that left a debt, whichever store rang
/// it; a fiş the reader could not open (<see cref="VaultAccess"/>) says nothing of its invoice and is offered to nobody
/// — every invoice endpoint would refuse them.</para>
/// <para><b>The shop's current mode only</b>, as an order's invoice is shown: a demo's invoice is not shown once the
/// shop invoices through PayFlex — it never stood in the way of a real one, and is not one.</para>
/// <para><b>"May issue" is asked only for whoever issues</b> — an owner or a stock officer. A seller's rows cost no
/// second read, and are never offered what the endpoint would refuse.</para>
/// </remarks>
public sealed class SaleInvoiceBadges(IApplicationDbContext context, ICurrentUser currentUser)
{
    /// <summary>The badges of these fişler, by fiş id. A fiş with nothing to show and nothing to do has no entry.</summary>
    public async Task<IReadOnlyDictionary<int, SaleInvoiceBadgeDto>> ForSalesAsync(
        IReadOnlyCollection<int> saleDocumentIds,
        CancellationToken cancellationToken
    )
    {
        if (saleDocumentIds.Count == 0)
            return new Dictionary<int, SaleInvoiceBadgeDto>();

        var (mode, invoices) = await InvoicesOfAsync(saleDocumentIds, cancellationToken);

        // Only a fiş with no invoice, or one left refused, can still be issued — and only by one who issues.
        var open = saleDocumentIds
            .Where(id => !invoices.TryGetValue(id, out var invoice) || IsUnresolved(invoice.Status))
            .ToList();
        var issuable = currentUser.CanManageStore && open.Count > 0 ? await IssuableAsync(open, cancellationToken) : [];

        return saleDocumentIds
            .Distinct()
            .Select(id => (Id: id, Badge: BadgeOf(mode, invoices.GetValueOrDefault(id), issuable.Contains(id))))
            .Where(entry => entry.Badge is not null)
            .ToDictionary(entry => entry.Id, entry => entry.Badge!);
    }

    /// <summary>The badge of one fiş already read with its lines — the fiş screen's.</summary>
    public async Task<SaleInvoiceBadgeDto?> ForSaleAsync(SaleDocument document, CancellationToken cancellationToken)
    {
        var (mode, invoices) = await InvoicesOfAsync([document.Id], cancellationToken);
        var invoice = invoices.GetValueOrDefault(document.Id);

        var mayIssue =
            currentUser.CanManageStore
            && (invoice is null || IsUnresolved(invoice.Status))
            && SaleInvoiceRules.Refusal(SaleInvoiceFacts.Of(document)) is null;

        return BadgeOf(mode, invoice, mayIssue);
    }

    private sealed record InvoiceRow(int SaleDocumentId, InvoiceStatus Status, string? InvoiceNumber);

    private static bool IsUnresolved(InvoiceStatus status) =>
        status is InvoiceStatus.Failed or InvoiceStatus.Unissuable;

    private static SaleInvoiceBadgeDto? BadgeOf(InvoicingMode mode, InvoiceRow? invoice, bool mayIssue) =>
        invoice is null && !mayIssue
            ? null
            : new SaleInvoiceBadgeDto(invoice?.Status, mode, invoice?.InvoiceNumber, mayIssue);

    /// <summary>The shop's mode, and the invoices these fişler have in it.</summary>
    private async Task<(InvoicingMode Mode, Dictionary<int, InvoiceRow> Invoices)> InvoicesOfAsync(
        IReadOnlyCollection<int> saleDocumentIds,
        CancellationToken cancellationToken
    )
    {
        var mode = await context.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);
        var readable = Readable();

        var invoices = await context
            .Invoices.AsNoTracking()
            .Where(i => i.Mode == mode && i.SaleDocumentId != null && saleDocumentIds.Contains(i.SaleDocumentId.Value))
            .Where(i => readable.Any(d => d.Id == i.SaleDocumentId))
            .Select(i => new InvoiceRow(i.SaleDocumentId!.Value, i.Status, i.InvoiceNumber))
            .ToDictionaryAsync(i => i.SaleDocumentId, cancellationToken);

        return (mode, invoices);
    }

    /// <summary>The fişler of the drawers this reader works — the fiş screen's own rule, inlined as a subquery.</summary>
    private IQueryable<SaleDocument> Readable()
    {
        var workable = context.Vaults.AsNoTracking().OfAnyKind().Accessible(currentUser);
        return context.SaleDocuments.AsNoTracking().Where(d => workable.Any(v => v.Id == d.VaultId));
    }

    /// <summary>Those of the fişler that are a plain sale, by the one rule the issue itself applies.</summary>
    private async Task<HashSet<int>> IssuableAsync(
        IReadOnlyCollection<int> saleDocumentIds,
        CancellationToken cancellationToken
    )
    {
        var facts = await Readable()
            .Where(d => saleDocumentIds.Contains(d.Id))
            .Select(d => new
            {
                d.Id,
                d.Status,
                HasCustomer = d.CustomerId != null,
                d.Currency,
                ItemKinds = d.Items.Select(item => item.Kind).ToList(),
                TenderKinds = d.Tenders.Select(tender => tender.Kind).ToList(),
            })
            // Two independent collections on every row: joined, a page of fişler comes back once per item per tender.
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return
        [
            .. facts
                .Where(d =>
                    SaleInvoiceRules.Refusal(
                        new SaleInvoiceFacts(d.Status, d.HasCustomer, d.Currency, d.ItemKinds, d.TenderKinds)
                    )
                        is null
                )
                .Select(d => d.Id),
        ];
    }
}
