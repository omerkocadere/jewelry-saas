using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.GetSaleInvoiceFile;

/// <summary>The PDF of the fiş's invoice.</summary>
/// <remarks>
/// Made on request and never stored — it carries the buyer's identity. A demo invoice is drawn here, from what was issued
/// and the customer's card as it is now; a PayFlex one is fetched from PayFlex.
/// </remarks>
public sealed record GetSaleInvoiceFileQuery(int Id) : IQuery<InvoiceFile>, ITenantScoped;

internal sealed class GetSaleInvoiceFileQueryHandler(
    InvoiceFiles files,
    SaleInvoiceReader sales,
    ICurrentUser currentUser
) : IQueryHandler<GetSaleInvoiceFileQuery, InvoiceFile>
{
    public async Task<Result<InvoiceFile>> Handle(GetSaleInvoiceFileQuery request, CancellationToken cancellationToken)
    {
        var found = await sales.FindInvoiceAsync(request.Id, cancellationToken);
        if (found.IsFailure)
            return Result.Failure<InvoiceFile>(found.Error);

        var (fis, settings, invoice) = found.Value;

        return await files.ReadAsync(currentUser.TenantId!.Value, settings, invoice, ReadPartyAsync, cancellationToken);

        // The buyer as their card is now: the invoice's row keeps nobody's identity to draw them from. Not asked whether
        // the card could be invoiced today — this invoice was.
        async Task<Result<SaleParty>> ReadPartyAsync(CancellationToken ct) =>
            await sales.CounterpartyOfAsync(fis, ct) is { } counterparty
                ? new SaleParty(SaleInvoiceDraft.BuyerAsIssued(counterparty), fis.OccurredAt)
                : Result.Failure<SaleParty>(InvoicingErrors.SaleCounterpartyRequired);
    }
}
