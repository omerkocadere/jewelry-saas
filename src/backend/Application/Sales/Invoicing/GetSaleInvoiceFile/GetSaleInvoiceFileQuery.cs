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
    InvoiceIssuer issuer,
    InvoiceFiles files,
    SaleInvoiceReader sales,
    ICurrentUser currentUser
) : IQueryHandler<GetSaleInvoiceFileQuery, InvoiceFile>
{
    public async Task<Result<InvoiceFile>> Handle(GetSaleInvoiceFileQuery request, CancellationToken cancellationToken)
    {
        var found = await sales.FindAsync(request.Id, cancellationToken);
        if (found.IsFailure)
            return Result.Failure<InvoiceFile>(found.Error);

        var fis = found.Value;
        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await issuer.FindForSaleAsync(tenantId, fis.Id, settings.Mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceFile>(InvoicingErrors.NotInvoiced);

        return await files.ReadAsync(tenantId, settings, invoice, ReadPartyAsync, cancellationToken);

        // The buyer as their card is now: the invoice's row keeps nobody's identity to draw them from.
        async Task<Result<SaleParty>> ReadPartyAsync(CancellationToken ct)
        {
            if (await sales.CustomerOfAsync(fis, ct) is not { } customer)
                return Result.Failure<SaleParty>(InvoicingErrors.SaleCustomerRequired);

            var buyer = SaleInvoiceDraft.BuyerOf(customer);
            return buyer.IsFailure
                ? Result.Failure<SaleParty>(buyer.Error)
                : new SaleParty(buyer.Value, fis.OccurredAt);
        }
    }
}
