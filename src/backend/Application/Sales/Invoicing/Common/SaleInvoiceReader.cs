using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>A fiş as its invoice reads it: its lines, its customer's card, and the names of the coins on it.</summary>
/// <param name="Customer">The fiş's customer as their card is now — a deleted one too. Null when the fiş names none.</param>
/// <param name="CoinCodes">The catalog code of every coin sold on the fiş, by its id.</param>
public sealed record SaleToInvoice(
    SaleDocument Document,
    Counterparty? Counterparty,
    IReadOnlyDictionary<int, string> CoinCodes
);

/// <summary>A fiş that has an invoice, with it: what a question about that invoice starts from.</summary>
/// <param name="Fis">The fiş itself, without its lines.</param>
/// <param name="Settings">The tenant's settings as they are now — the defaults when it never saved any.</param>
/// <param name="Invoice">The fiş's invoice for a tenant in that mode (<see cref="InvoiceQueries"/>), as it stands. Read, not tracked.</param>
public sealed record SaleInvoiceInHand(SaleDocument Fis, InvoicingSettings Settings, Invoice Invoice);

/// <summary>
/// Reads a fiş for whoever is asking about its invoice — and refuses a fiş they may not read.
/// </summary>
/// <remarks>
/// <b>The drawer decides.</b> The endpoints admit an owner or a stock officer, but the tenant filter does not narrow to
/// a store: a stock officer reads the fişler of the drawers they work (<see cref="VaultAccess"/>), as on the fiş screen
/// itself, and invoices no other. Reading is the rule, not writing: a fiş rung on a drawer since closed is still a sale,
/// and still invoiced.
/// </remarks>
public sealed class SaleInvoiceReader(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    InvoicingSettingsService invoicingSettings,
    IGoldCoinCatalog coinCatalog
)
{
    /// <summary>
    /// The fiş's invoice in the tenant's mode, with the fiş and the tenant's settings — for whoever shows it, draws its
    /// PDF or asks after it.
    /// </summary>
    /// <returns>
    /// The reader's own refusal of a fiş they may not read; <see cref="InvoicingErrors.NotInvoiced"/> for one that has
    /// no invoice.
    /// </returns>
    /// <remarks>
    /// <para><b>The fiş first.</b> One this user may not read tells them nothing else — not the tenant's mode, not
    /// whether it was ever invoiced. Every question about a fiş's invoice opens this way, so the order is written once
    /// rather than kept in step across three handlers.</para>
    /// <para><b>Read, not tracked.</b> Nothing here changes the invoice: whoever asks PayFlex after it reads it again
    /// once it is held (<c>InvoiceIssuer.RefreshAsync</c>), and a copy this context kept would be the stale one.</para>
    /// </remarks>
    public async Task<Result<SaleInvoiceInHand>> FindInvoiceAsync(
        int saleDocumentId,
        CancellationToken cancellationToken
    )
    {
        var fis = await LoadAsync(context.SaleDocuments.AsNoTracking(), saleDocumentId, cancellationToken);
        if (fis.IsFailure)
            return Result.Failure<SaleInvoiceInHand>(fis.Error);

        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await context
            .Invoices.AsNoTracking()
            .StandingIn(settings.Mode)
            .RealFirst()
            .OfSale(fis.Value.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return invoice is null
            ? Result.Failure<SaleInvoiceInHand>(InvoicingErrors.NotInvoiced)
            : new SaleInvoiceInHand(fis.Value, settings, invoice);
    }

    /// <summary>The fiş with everything its invoice is figured from.</summary>
    public async Task<Result<SaleToInvoice>> ReadAsync(int saleDocumentId, CancellationToken cancellationToken)
    {
        var found = await LoadAsync(
            // Two independent collections: joined, every item would come back once per tender.
            context.SaleDocuments.AsNoTracking().Include(d => d.Items).Include(d => d.Tenders).AsSplitQuery(),
            saleDocumentId,
            cancellationToken
        );
        if (found.IsFailure)
            return Result.Failure<SaleToInvoice>(found.Error);

        var document = found.Value;
        var coinIds = document
            .Items.Where(item => item.GoldCoinId is not null)
            .Select(item => item.GoldCoinId!.Value)
            .Distinct()
            .ToList();

        // Named off the sarrafiye catalog the counter already holds rather than read again for one fiş. A fiş with no
        // coin on it does not ask even that.
        var coinCodes = new Dictionary<int, string>();
        if (coinIds.Count > 0)
        {
            var catalog = await coinCatalog.AllAsync(cancellationToken);
            foreach (var id in coinIds)
            {
                if (catalog.TryGetValue(id, out var coin))
                    coinCodes[id] = coin.Code;
            }
        }

        return new SaleToInvoice(document, await CounterpartyOfAsync(document, cancellationToken), coinCodes);
    }

    /// <summary>
    /// The fiş's customer as their card is now. A card since deleted is read too: the sale was made to them, and an
    /// invoice already issued is still theirs.
    /// </summary>
    public async Task<Counterparty?> CounterpartyOfAsync(SaleDocument document, CancellationToken cancellationToken) =>
        document.CounterpartyId is { } counterpartyId
            ? await context
                .Counterparties.WithDeleted()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == counterpartyId, cancellationToken)
            : null;

    private async Task<Result<SaleDocument>> LoadAsync(
        IQueryable<SaleDocument> documents,
        int saleDocumentId,
        CancellationToken cancellationToken
    )
    {
        var document = await documents.FirstOrDefaultAsync(d => d.Id == saleDocumentId, cancellationToken);
        if (document is null)
            return Result.Failure<SaleDocument>(SaleErrors.NotFound(saleDocumentId));

        var readable = await VaultAccess.EnsureReadableAsync(context, currentUser, document.VaultId, cancellationToken);
        return readable.IsFailure ? Result.Failure<SaleDocument>(readable.Error) : document;
    }
}
