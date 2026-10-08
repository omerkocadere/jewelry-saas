using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Counterparties;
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

/// <summary>
/// Reads a fiş for whoever is asking about its invoice — and refuses a fiş they may not read.
/// </summary>
/// <remarks>
/// <b>The drawer decides.</b> The endpoints admit an owner or a stock officer, but the tenant filter does not narrow to a
/// store: a stock officer reads the fişler of the drawers they work (<see cref="VaultAccess"/>), as on the fiş screen
/// itself, and invoices no other. Reading is the rule, not writing: a fiş rung on a drawer since closed is still a sale,
/// and still invoiced.
/// </remarks>
public sealed class SaleInvoiceReader(IApplicationDbContext context, ICurrentUser currentUser)
{
    /// <summary>The fiş itself, without its lines — for a question about an invoice it already has.</summary>
    public Task<Result<SaleDocument>> FindAsync(int saleDocumentId, CancellationToken cancellationToken) =>
        LoadAsync(context.SaleDocuments.AsNoTracking(), saleDocumentId, cancellationToken);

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
        var coinCodes =
            coinIds.Count == 0
                ? []
                : await context
                    .GoldCoins.AsNoTracking()
                    .Where(coin => coinIds.Contains(coin.Id))
                    .ToDictionaryAsync(coin => coin.Id, coin => coin.Code, cancellationToken);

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
