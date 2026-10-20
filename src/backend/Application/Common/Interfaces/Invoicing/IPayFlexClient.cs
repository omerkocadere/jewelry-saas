using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Application.Common.Interfaces.Invoicing;

/// <summary>
/// Innova PayFlex's e-invoice service (ClientInterface, SOAP). Implemented in Infrastructure; a failure to reach it
/// comes back as <c>InvoicingErrors.PayFlexUnavailable</c>, never as an exception.
/// </summary>
/// <remarks>
/// <para><b>Sending is never retried here.</b> A send that times out may have issued the invoice: the answer is
/// <see cref="PayFlexOutcome.Unknown"/>, and the next step is <see cref="InquireAsync"/>, not another send.</para>
/// <para>The client logs nothing sent or received beyond the operation and PayFlex's code: the body carries the password
/// and the buyer's identity. A refusal's reason is logged once, identity numbers masked, by the issuer that records
/// it.</para>
/// </remarks>
public interface IPayFlexClient
{
    /// <summary>
    /// Asks PayFlex about the account's prefixes — proving the account, and that each one given numbers what it is meant
    /// to: e-Arşiv internet sales, e-Arşiv normal sales, e-Fatura. Refused as <c>PayFlexInvalidCredentials</c>,
    /// <c>PayFlexUnknownPrefix</c>, <c>PayFlexPrefixNotForInternetSales</c>, <c>PayFlexPrefixNotForCounterSales</c> or
    /// <c>PayFlexPrefixNotEInvoice</c>.
    /// </summary>
    Task<Result> VerifyAsync(
        PayFlexCredentials credentials,
        PayFlexPrefixes prefixes,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// The buyer's e-Fatura mailbox, when the number — a company's VKN or a person's TCKN — is registered for e-Fatura;
    /// null when it is not. No answer from PayFlex is <c>PayFlexUnavailable</c>, never null.
    /// </summary>
    Task<Result<string?>> FindEInvoiceMailboxAsync(
        PayFlexCredentials credentials,
        string identityNumber,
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

    /// <summary>
    /// <paramref name="invoice"/> rendered as PayFlex would issue it, without issuing it: no number taken from the prefix
    /// (the counter stood still over three previews, and the next send took the next number — 2026-10-20), the number
    /// left blank and the page marked "SURETİR". What the send would be refused for is the error the send's refusal would
    /// be (<see cref="PayFlexCodes.ErrorOf"/>); the buyer is never mailed.
    /// </summary>
    Task<Result<byte[]>> PreviewPdfAsync(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        CancellationToken cancellationToken
    );
}
