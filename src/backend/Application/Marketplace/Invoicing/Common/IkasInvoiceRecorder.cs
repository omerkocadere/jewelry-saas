using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>
/// Records a delivered live invoice on its order in ikas — the PDF, its number, and where PayFlex shows it. Anything
/// short of that is left for the next look, and comes back as why.
/// </summary>
/// <remarks>
/// Only ever a live invoice, and only on a server that issues them: a demo or a test invoice is no invoice, and the
/// customer's order must not carry one.
/// </remarks>
public sealed class IkasInvoiceRecorder(
    IApplicationDbContext context,
    IPayFlexClient payFlex,
    IIkasClient ikas,
    IkasCredentialsReader ikasCredentials,
    InvoicingSettingsService invoicingSettings,
    TimeProvider timeProvider,
    ILogger<IkasInvoiceRecorder> logger
) : IChannelInvoiceRecorder
{
    public async Task<Result> RecordAsync(
        InvoicingSettings settings,
        Invoice invoice,
        PayFlexCredentials credentials,
        CancellationToken cancellationToken
    )
    {
        if (
            !invoicingSettings.LiveAllowed
            || invoice.Mode != InvoicingMode.PayFlexLive
            || invoice.Status != InvoiceStatus.Issued
            || invoice.ChannelRecordedAt is not null
        )
            return Result.Success();

        // The tenant's ikas connection has already refused us: asked again, it would only feed the error rate at which ikas
        // locks the app out. Connecting ikas again lifts the halt, and the next look records the invoice.
        if (settings.AutoIssueHalt == AutoIssueHalt.IkasConnection)
            return Result.Success();

        var ikasAccount = await ikasCredentials.ReadAsync(invoice.TenantId, cancellationToken);
        if (ikasAccount.IsFailure)
            return ikasAccount;

        // Written once, ever: a write ikas took whose answer never reached us would otherwise be written again on the
        // next look — a second invoice on the customer's order. ikas is asked first; one already there is recorded here.
        var current = await ikas.GetOrderAsync(ikasAccount.Value, invoice.ExternalOrderId!, cancellationToken);
        if (current.IsFailure)
            return current;
        if (
            current.Value.Invoices.Any(i =>
                string.Equals(i.InvoiceNumber, invoice.InvoiceNumber, StringComparison.Ordinal)
            )
        )
        {
            invoice.MarkRecordedInChannel(timeProvider.GetUtcNow());
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        var pdf = await payFlex.DownloadPdfAsync(credentials, invoice.TrackNumber, cancellationToken);
        if (pdf.IsFailure)
            return pdf;

        var recorded = await ikas.AddOrderInvoiceAsync(
            ikasAccount.Value,
            new IkasOrderInvoiceRecord(
                invoice.ExternalOrderId!,
                invoice.InvoiceNumber!,
                invoice.BuyerIsCompany,
                pdf.Value,
                invoice.ViewUrl,
                invoice.TrackNumber
            ),
            cancellationToken
        );
        if (recorded.IsFailure)
        {
            logger.LogWarning("ikas did not record invoice {InvoiceId} ({Error})", invoice.Id, recorded.Error.Code);
            return recorded;
        }

        invoice.MarkRecordedInChannel(timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
