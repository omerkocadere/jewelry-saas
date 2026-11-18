using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.PreviewSaleInvoice;

/// <summary>The invoice a fiş would get — figured from the fiş and its customer's card as they are now, not issued.</summary>
/// <param name="LaborSharePercent">The workmanship share to figure it at; left empty, the tenant's own.</param>
/// <param name="VatPercent">The VAT rate to figure it at; left empty, the law's ordinary one.</param>
/// <remarks>
/// Asked again as the issuer changes the share or the rate: the figures are always the server's. Refused with the reason
/// a fiş gets no invoice — it has one already, cancelled, no customer on it, not a plain sale, settings unfinished, a
/// company's card with no tax number.
/// </remarks>
public sealed record PreviewSaleInvoiceQuery(int Id, decimal? LaborSharePercent, decimal? VatPercent)
    : IQuery<SaleInvoicePreviewDto>,
        ITenantScoped;

internal sealed class PreviewSaleInvoiceQueryHandler(
    InvoiceIssuer issuer,
    InvoicingSettingsService invoicingSettings,
    SaleInvoiceReader sales,
    ICurrentUser currentUser
) : IQueryHandler<PreviewSaleInvoiceQuery, SaleInvoicePreviewDto>
{
    public async Task<Result<SaleInvoicePreviewDto>> Handle(
        PreviewSaleInvoiceQuery request,
        CancellationToken cancellationToken
    )
    {
        var sale = await sales.ReadAsync(request.Id, cancellationToken);
        if (sale.IsFailure)
            return Result.Failure<SaleInvoicePreviewDto>(sale.Error);

        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);
        if (invoicingSettings.EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<SaleInvoicePreviewDto>(locked.Error);

        var (document, counterparty, coinCodes) = sale.Value;

        // What the issue itself would answer first: a screen that has not heard of the fiş's invoice yet learns of it
        // here, not after its figures were read and its button pressed.
        var source = InvoiceSource.Sale(tenantId, document.Id, document.DocumentNo);
        if (
            await issuer.EnsureNotInvoicedAsync(source, settings.Mode, cancellationToken) is
            { IsFailure: true } invoiced
        )
            return Result.Failure<SaleInvoicePreviewDto>(invoiced.Error);
        var figured = SaleInvoiceDraft.BasisOf(settings, document, counterparty, coinCodes);
        if (figured.IsFailure)
            return Result.Failure<SaleInvoicePreviewDto>(figured.Error);

        var basis = figured.Value;
        var terms = new SaleInvoiceTerms(request.LaborSharePercent, request.VatPercent);

        // A share not given yet is no refusal: the dialog is where it is typed, and it is shown without figures until then.
        var plan = basis.Plan(terms);
        if (plan.IsFailure && plan.Error != InvoicingErrors.SaleLaborShareRequired)
            return Result.Failure<SaleInvoicePreviewDto>(plan.Error);

        return new SaleInvoicePreviewDto(
            settings.Mode,
            basis.Scheme,
            basis.Buyer.DisplayName,
            PayFlexInvoiceComposer.MayTakeEInvoice(basis.Buyer, settings.Mode),
            BuyerIdentified: basis.Buyer.IsIdentified,
            basis.LaborSharePercentUnder(terms),
            SaleInvoiceBasis.VatPercentUnder(terms),
            basis.DefaultLaborSharePercent,
            TaxSchemes.DefaultVatPercent,
            TaxSchemes.AllowedVatPercents,
            plan.IsSuccess ? InvoiceFiguresDto.Of(plan.Value) : null
        );
    }
}
