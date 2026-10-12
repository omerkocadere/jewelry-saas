using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Sales.Invoicing.IssueSaleInvoice;

/// <summary>Issues the invoice of one sale fiş, in the shop's mode — the "Fatura kes" button.</summary>
/// <param name="Mode">The mode the issuer confirmed — the demo, a test invoice or a real one.</param>
/// <param name="LaborSharePercent">The workmanship share to issue it at; left empty, the shop's own.</param>
/// <param name="VatPercent">The VAT rate to issue it at; left empty, the law's ordinary one.</param>
/// <remarks>
/// <para>A fiş gets one invoice per mode, ever: a second request finds the first and is refused. A refused invoice may
/// be issued again; one whose outcome PayFlex has not told us yet is asked about first, never sent twice.</para>
/// <para>The request carries the share and the rate and nothing else: the figures are worked out here, from the fiş, and
/// the buyer is the fiş's customer.</para>
/// <para>Refused when the shop's mode is no longer the one confirmed — moved by another tab or another admin while the
/// dialog was open — or the issuer, told it was a demo, would issue a real invoice.</para>
/// <para>Answers with the invoice as issued and the badge the fiş's lists would now read for it.</para>
/// </remarks>
public sealed record IssueSaleInvoiceCommand(
    int Id,
    InvoicingMode Mode,
    decimal? LaborSharePercent,
    decimal? VatPercent
) : ICommand<SaleInvoiceDto>, ITenantScoped;

internal sealed class IssueSaleInvoiceCommandHandler(
    InvoiceIssuer issuer,
    InvoicingSettingsService invoicingSettings,
    SaleInvoiceReader sales,
    SaleInvoiceBadges badges,
    ICurrentUser currentUser,
    IComplianceScreening screening
) : ICommandHandler<IssueSaleInvoiceCommand, SaleInvoiceDto>
{
    public async Task<Result<SaleInvoiceDto>> Handle(
        IssueSaleInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        // The fiş first: one this user may not read tells them nothing else — not the shop's mode, not its settings.
        var sale = await sales.ReadAsync(request.Id, cancellationToken);
        if (sale.IsFailure)
            return Result.Failure<SaleInvoiceDto>(sale.Error);

        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);
        if (settings.Mode != request.Mode)
            return Result.Failure<SaleInvoiceDto>(InvoicingErrors.ModeChanged);

        var (document, counterparty, coinCodes) = sale.Value;

        // An invoice is a transaction with the buyer too: screened before it is sent, held like a sale.
        if (counterparty is not null)
        {
            var verdict = await screening.ScreenAsync(
                tenantId,
                counterparty.Id,
                ScreeningTrigger.InvoiceIssue,
                cancellationToken
            );
            if (verdict.Held)
                return Result.Failure<SaleInvoiceDto>(ComplianceErrors.ApprovalRequired);
        }

        var terms = new SaleInvoiceTerms(request.LaborSharePercent, request.VatPercent);

        var issued = await issuer.IssueAsync(
            settings,
            InvoiceSource.Sale(tenantId, document.Id, document.DocumentNo),
            () => SaleInvoiceDraft.Prepare(settings, document, counterparty, coinCodes, terms),
            InvoiceOrigin.Manual,
            cancellationToken
        );

        return issued.IsFailure
            ? Result.Failure<SaleInvoiceDto>(issued.Error)
            : await badges.WithBadgeAsync(issued.Value, cancellationToken);
    }
}
