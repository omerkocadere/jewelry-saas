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
/// <para>Serves <see cref="ITenantScoped"/> reads: the rows are the session's tenant's, through the tenant
/// filter.</para>
/// <para><b>The drawer decides here too.</b> A customer's ledger lists every fiş that left a debt, whichever store rang
/// it; a fiş the reader could not open (<see cref="VaultAccess"/>) says nothing of its invoice and is offered to nobody
/// — every invoice endpoint would refuse them.</para>
/// <para><b>The invoice of the mode the tenant is in — or its real one, whatever the mode</b>
/// (<see cref="InvoiceQueries"/>), as an order's is shown. A badge names the mode its invoice was issued in, so a real
/// one read from the demo is not taken for a demo; with no invoice, the mode one would be issued in.</para>
/// <para><b>"May issue" is asked only for whoever issues</b> — an owner or a stock officer. A seller's rows cost no
/// second read, and are never offered what the endpoint would refuse.</para>
/// <para><b>Why not is said in one place</b>: on the fiş's own screen, to one who issues, of a sale — where the button is
/// looked for and missed. A list has no room for reasons, and nobody looks for the invoice of a purchase or of a fiş
/// that was cancelled.</para>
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
            .Where(id => !invoices.TryGetValue(id, out var invoice) || invoice.Status.IsUnresolved())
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

        if (!currentUser.CanManageStore || invoice is { } settled && !settled.Status.IsUnresolved())
            return BadgeOf(mode, invoice, mayIssue: false);

        var facts = SaleInvoiceFacts.Of(document);
        var refusal = SaleInvoiceRules.Refusal(facts);
        return BadgeOf(mode, invoice, mayIssue: refusal is null, refusal: facts.IsASale ? refusal?.Code : null);
    }

    /// <summary>
    /// A fiş's invoice in hand — just read, just issued, just asked after — with the badge the fiş's lists would read
    /// for it this moment: what every question and command about one fiş's invoice answers with.
    /// </summary>
    /// <remarks>
    /// <para>The dialog that asks is opened over a list, and that list redraws the fiş's chip from the answer. Left to
    /// make the badge itself, it could only guess "may be issued again" from the status — and be wrong for a refused
    /// invoice on a fiş that has since stopped being a plain sale.</para>
    /// <para>The invoice is the caller's: it is the row a list would pick too (<see cref="InvoiceQueries"/>), so it is
    /// not read a second time. Only "may this reader issue it again" is asked, and only of a refused one — by
    /// <see cref="IssuableAsync"/>, the rule the lists ask of a page.</para>
    /// </remarks>
    public async Task<SaleInvoiceDto> WithBadgeAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        var saleDocumentId = invoice.SaleDocumentId!.Value;
        var mayIssue =
            currentUser.CanManageStore
            && invoice.Status.IsUnresolved()
            && (await IssuableAsync([saleDocumentId], cancellationToken)).Contains(saleDocumentId);

        return new SaleInvoiceDto(
            InvoiceStateDto.From(invoice),
            new SaleInvoiceBadgeDto(invoice.Status, invoice.Mode, invoice.InvoiceNumber, mayIssue)
        );
    }

    private sealed record InvoiceRow(
        int SaleDocumentId,
        InvoicingMode Mode,
        InvoiceStatus Status,
        string? InvoiceNumber
    );

    private static SaleInvoiceBadgeDto? BadgeOf(
        InvoicingMode mode,
        InvoiceRow? invoice,
        bool mayIssue,
        string? refusal = null
    ) =>
        invoice is null && !mayIssue && refusal is null
            ? null
            : new SaleInvoiceBadgeDto(
                invoice?.Status,
                invoice?.Mode ?? mode,
                invoice?.InvoiceNumber,
                mayIssue,
                refusal
            );

    /// <summary>The tenant's mode, and the invoice each of these fişler has for a tenant in it.</summary>
    private async Task<(InvoicingMode Mode, Dictionary<int, InvoiceRow> Invoices)> InvoicesOfAsync(
        IReadOnlyCollection<int> saleDocumentIds,
        CancellationToken cancellationToken
    )
    {
        var mode = await context.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);
        var readable = Readable();

        var rows = await context
            .Invoices.AsNoTracking()
            .StandingIn(mode)
            .Where(i => i.SaleDocumentId != null && saleDocumentIds.Contains(i.SaleDocumentId.Value))
            .Where(i => readable.Any(d => d.Id == i.SaleDocumentId))
            .RealFirst()
            .Select(i => new InvoiceRow(i.SaleDocumentId!.Value, i.Mode, i.Status, i.InvoiceNumber))
            .ToListAsync(cancellationToken);

        // Real first, so the first row of a fiş is its invoice.
        return (mode, rows.DistinctBy(row => row.SaleDocumentId).ToDictionary(row => row.SaleDocumentId));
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
            // A cancelled fiş, one with no customer, one not in lira is refused whatever it holds: its lines are
            // not read for the page. The rule below still has the last word on every fiş that is left.
            .Where(SaleInvoiceRules.HeaderAllows)
            .Select(d => new
            {
                d.Id,
                d.Status,
                HasCounterparty = d.CounterpartyId != null,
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
                        new SaleInvoiceFacts(d.Status, d.HasCounterparty, d.Currency, d.ItemKinds, d.TenderKinds)
                    )
                        is null
                )
                .Select(d => d.Id),
        ];
    }
}
