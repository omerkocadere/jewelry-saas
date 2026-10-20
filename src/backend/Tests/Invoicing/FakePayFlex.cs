using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>PayFlex, answering what it is told to and counting what it was sent.</summary>
internal sealed class FakePayFlex : IPayFlexClient
{
    public Result<PayFlexAnswer> SendAnswer { get; set; } =
        new PayFlexAnswer(PayFlexOutcome.Accepted, "KGA2026000000001", 42, "https://view/1");

    public Result<PayFlexAnswer> InquiryAnswer { get; set; } =
        new PayFlexAnswer(PayFlexOutcome.Delivered, "KGA2026000000001", ViewUrl: "https://view/1");

    public List<PayFlexInvoice> Sent { get; } = [];

    /// <summary>How many times it was asked what became of an invoice.</summary>
    public int Inquiries { get; private set; }

    /// <summary>What it says when asked whether an account and its prefixes are real — set to a failure for the account it refuses.</summary>
    public Result VerifyAnswer { get; set; } = Result.Success();

    /// <summary>The accounts it was asked to vouch for.</summary>
    public List<PayFlexCredentials> Verified { get; } = [];

    public Task<Result> VerifyAsync(
        PayFlexCredentials credentials,
        PayFlexPrefixes prefixes,
        CancellationToken cancellationToken
    )
    {
        Verified.Add(credentials);
        return Task.FromResult(VerifyAnswer);
    }

    /// <summary>The e-Fatura mailboxes it knows, by VKN or TCKN: nobody else is registered for e-Fatura.</summary>
    public Dictionary<string, string> Mailboxes { get; } = [];

    /// <summary>Whose mailbox it was asked after, in order.</summary>
    public List<string> MailboxesAsked { get; } = [];

    /// <summary>Set for a PayFlex that gives no answer when asked whose mailbox a number is.</summary>
    public Error? MailboxFailure { get; set; }

    public Task<Result<string?>> FindEInvoiceMailboxAsync(
        PayFlexCredentials credentials,
        string identityNumber,
        CancellationToken cancellationToken
    )
    {
        MailboxesAsked.Add(identityNumber);
        return Task.FromResult(
            MailboxFailure is { } failure
                ? Result.Failure<string?>(failure)
                : Result.Success(Mailboxes.GetValueOrDefault(identityNumber))
        );
    }

    public Task<Result<PayFlexAnswer>> SendAsync(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        CancellationToken cancellationToken
    )
    {
        Sent.Add(invoice);
        return Task.FromResult(SendAnswer);
    }

    public Task<Result<PayFlexAnswer>> InquireAsync(
        PayFlexCredentials credentials,
        Guid trackNumber,
        CancellationToken cancellationToken
    )
    {
        Inquiries++;
        return Task.FromResult(InquiryAnswer);
    }

    public Task<Result<byte[]>> DownloadPdfAsync(
        PayFlexCredentials credentials,
        Guid trackNumber,
        CancellationToken cancellationToken
    ) => Task.FromResult(Result.Success("%PDF-1.7 demo"u8.ToArray()));

    /// <summary>The invoices it was asked to render without issuing, in order.</summary>
    public List<PayFlexInvoice> Previewed { get; } = [];

    /// <summary>What it answers a preview — set to a failure for one it refuses.</summary>
    public Result<byte[]> PreviewAnswer { get; set; } = "%PDF-1.7 preview"u8.ToArray();

    public Task<Result<byte[]>> PreviewPdfAsync(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        CancellationToken cancellationToken
    )
    {
        Previewed.Add(invoice);
        return Task.FromResult(PreviewAnswer);
    }
}
