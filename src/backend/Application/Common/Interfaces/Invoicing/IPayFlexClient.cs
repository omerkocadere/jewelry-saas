using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Common.Interfaces.Invoicing;

/// <summary>
/// Innova PayFlex's e-invoice service (ClientInterface, SOAP). Implemented in Infrastructure; a failure to reach it
/// comes back as <c>InvoicingErrors.PayFlexUnavailable</c>, never as an exception.
/// </summary>
/// <remarks>
/// <para><b>Sending is never retried here.</b> A send that times out may have issued the invoice: the answer is
/// <see cref="PayFlexOutcome.Unknown"/>, and the next step is <see cref="InquireAsync"/>, not another send.</para>
/// <para>Nothing sent or received is logged beyond the operation and PayFlex's code: the body carries the password and
/// the buyer's identity.</para>
/// </remarks>
public interface IPayFlexClient
{
    /// <summary>
    /// Asks PayFlex about the account's two prefixes — proving the account, and that each numbers what it is meant to:
    /// <paramref name="eArchivePrefix"/> e-Arşiv internet sales, <paramref name="eInvoicePrefix"/> e-Fatura. Refused as
    /// <c>PayFlexInvalidCredentials</c>, <c>PayFlexUnknownPrefix</c>, <c>PayFlexPrefixNotForInternetSales</c> or
    /// <c>PayFlexPrefixNotEInvoice</c>.
    /// </summary>
    Task<Result> VerifyAsync(
        PayFlexCredentials credentials,
        string eArchivePrefix,
        string eInvoicePrefix,
        CancellationToken cancellationToken
    );

    /// <summary>The buyer's e-Fatura mailbox, when the tax number is registered for e-Fatura; null when it is not.</summary>
    Task<Result<string?>> FindEInvoiceMailboxAsync(
        PayFlexCredentials credentials,
        string taxNumber,
        CancellationToken cancellationToken
    );

    Task<Result<PayFlexAnswer>> SendAsync(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        CancellationToken cancellationToken
    );

    /// <summary>What became of the invoice sent under <paramref name="trackNumber"/>.</summary>
    Task<Result<PayFlexAnswer>> InquireAsync(
        PayFlexCredentials credentials,
        Guid trackNumber,
        CancellationToken cancellationToken
    );

    /// <summary>The invoice's PDF, as PayFlex renders it.</summary>
    Task<Result<byte[]>> DownloadPdfAsync(
        PayFlexCredentials credentials,
        Guid trackNumber,
        CancellationToken cancellationToken
    );
}
