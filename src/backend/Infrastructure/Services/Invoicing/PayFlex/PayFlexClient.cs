using System.ServiceModel;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex.Generated;

namespace KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;

/// <summary>
/// Innova PayFlex's ClientInterface — SOAP, the only interface PayFlex offers (its test host answers nothing but the
/// WSDL; the vendor document names no REST). The proxy is generated from the live WSDL by <c>dotnet-svcutil</c>
/// (<c>Generated/dotnet-svcutil.params.json</c> regenerates it); this class turns its answers into ours.
/// </summary>
/// <remarks>
/// <para><b>PayFlex's own words decide.</b> Every response carries <c>Status</c> (0 success, −1 failure, −2 try again);
/// a send carries one per invoice too, and a call can succeed while its invoice failed. The live service answers a wrong
/// user name or password with <c>1375</c>, not the document's <c>0006</c>; both are read as such.</para>
/// <para><b>Nothing is logged but the operation and PayFlex's code</b> — never a body: it holds the password and the
/// buyer's identity. (A refused invoice's reason text, masked, is logged once by the issuer that records the refusal.)
/// A transport failure is <see cref="InvoicingErrors.PayFlexUnavailable"/>; for a send that means the
/// outcome is unknown, and the caller asks rather than sends again.</para>
/// </remarks>
internal sealed class PayFlexClient(PayFlexChannels channels, ILogger<PayFlexClient> logger) : IPayFlexClient
{
    /// <summary>
    /// No such invoice: <c>0008</c> "RefNumber tanımlı değil" in the vendor document; <c>1008</c> "Fatura bulunamadı."
    /// from the live service (2026-10-01).
    /// </summary>
    private static readonly IReadOnlySet<string> NoSuchInvoice = new HashSet<string>(StringComparer.Ordinal)
    {
        "0008",
        "1008",
    };

    /// <summary>"Bu zarf zaten sistemde var" — already in the system, reported as a success.</summary>
    private const string AlreadyInSystem = "9999";

    /// <summary>"SİSTEM HATASI" — PayFlex failing on its own side: no word on what was asked.</summary>
    private const string SystemError = "0001";

    /// <summary>
    /// The direction asked about: 2, an invoice we sent (1 is one received). Required by <c>InvoiceInquiry</c> on the live
    /// service ("'OperationDirectionType' alanı boş olmamalıdır"), though the 2019 document does not list the field; with
    /// it, the invoice is found by its UUID or number — not by its track number (measured 2026-10-01).
    /// </summary>
    private const int Outgoing = 2;

    /// <summary>The PDF rendering (<c>ViewContentType</c>).</summary>
    private const int PdfContent = 4;

    /// <summary>Envelope states that end an invoice's journey in failure (PayFlex <c>EnvelopeStatus</c>).</summary>
    private static readonly IReadOnlySet<int> FailedEnvelope = new HashSet<int>
    {
        1,
        3,
        4,
        9,
        10,
        11,
        12,
        13,
        14,
        15,
        16,
        17,
        18,
        19,
        20,
        21,
        22,
        23,
        25,
        26,
        27,
        28,
        29,
        30,
        31,
        32,
        33,
        35,
        36,
        38,
        40,
        42,
        43,
        44,
        45,
    };

    /// <summary>
    /// Envelope states that say the document is already in the system — 24 <i>InvoiceAlreadyExists</i>, 41
    /// <i>EnvelopeAlreadyExists</i>: duplicate signals, not refusals (PAYFLEX-EINVOICE-NOTES §7.2).
    /// </summary>
    /// <remarks>
    /// Our track number is new per attempt, so either most likely means this same invoice already reached GİB. Read as a
    /// refusal, it marked the row failed and let the sale be invoiced again under a new track number — a second legal
    /// invoice for one sale. Only a definitive <c>InvoiceStatus</c> (1, 6) fails an invoice.
    /// </remarks>
    private static readonly IReadOnlySet<int> AlreadyInSystemEnvelope = new HashSet<int> { 24, 41 };

    public async Task<Result> VerifyAsync(
        PayFlexCredentials credentials,
        PayFlexPrefixes prefixes,
        CancellationToken cancellationToken
    )
    {
        // An invoice numbered from a prefix of the wrong kind is refused when it is sent ("Belge ön eki bulunamadı"):
        // an online order is an internet sale, a fiş a normal one. So each prefix is refused here, before it is saved.
        // The e-Fatura one is asked last and always, so the account is proved even for a tenant with one e-Arşiv
        // prefix.
        (string? Prefix, PayFlexPrefixKind Kind, Func<string, Error> Refusal)[] expected =
        [
            (
                prefixes.OnlineEArchive,
                PayFlexPrefixKind.InternetEArchive,
                InvoicingErrors.PayFlexPrefixNotForInternetSales
            ),
            (
                prefixes.CounterEArchive,
                PayFlexPrefixKind.CounterEArchive,
                InvoicingErrors.PayFlexPrefixNotForCounterSales
            ),
            (prefixes.EInvoice, PayFlexPrefixKind.EInvoice, InvoicingErrors.PayFlexPrefixNotEInvoice),
        ];

        foreach (var (prefix, kind, refusal) in expected)
        {
            if (prefix is null)
                continue;

            var found = await PrefixAsync(credentials, prefix, cancellationToken);
            if (found.IsFailure)
                return found;
            if (PayFlexPrefixKinds.Of(found.Value.PrefixType, found.Value.SubPrefixType) != kind)
                return Result.Failure(refusal(prefix));
        }

        return Result.Success();
    }

    /// <summary>The prefix as PayFlex has it for the institution — or why it has none.</summary>
    private async Task<Result<GetPrefixResponse>> PrefixAsync(
        PayFlexCredentials credentials,
        string prefix,
        CancellationToken cancellationToken
    )
    {
        var answer = await CallAsync(
            credentials,
            "GetPrefix",
            service =>
                service.GetPrefixAsync(
                    new GetPrefixRequest
                    {
                        Header = PayFlexContractMapper.Header(credentials),
                        Prefix = prefix,
                        WithTemplateContent = false,
                    }
                ),
            cancellationToken
        );
        if (answer.IsFailure)
            return answer;

        var header = answer.Value.Header;
        if (header is { Status: 0 })
            return answer;
        if (PayFlexCodes.WrongCredentials.Contains(header?.ResponseCode ?? string.Empty))
            return Result.Failure<GetPrefixResponse>(InvoicingErrors.PayFlexInvalidCredentials);

        return Result.Failure<GetPrefixResponse>(
            header?.ResponseCode == PayFlexCodes.UnknownPrefix
                ? InvoicingErrors.PayFlexUnknownPrefix(prefix)
                : InvoicingErrors.PayFlexUnavailable
        );
    }

    public async Task<Result<string?>> FindEInvoiceMailboxAsync(
        PayFlexCredentials credentials,
        string identityNumber,
        CancellationToken cancellationToken
    )
    {
        var answer = await CallAsync(
            credentials,
            "CustomerInquiry",
            service =>
                service.CustomerInquiryAsync(
                    new CustomerInquiryRequest
                    {
                        Header = PayFlexContractMapper.Header(credentials),
                        IdentityNumbers = [identityNumber],
                    }
                ),
            cancellationToken
        );
        if (answer.IsFailure)
            return Result.Failure<string?>(answer.Error);

        var header = answer.Value.Header;
        if (PayFlexCodes.WrongCredentials.Contains(header?.ResponseCode ?? string.Empty))
            return Result.Failure<string?>(InvoicingErrors.PayFlexCredentialsRejected);

        // Only a success answers the question. "Not registered" is a success: every number PayFlex has no mailbox for —
        // a VKN, a TCKN, 11111111111, even a malformed one — comes back 0000 with IsExists false (live and test,
        // 2026-10-16). Any other answer — try again, its own failure, a refusal of the call — is no answer, and read as
        // "no" it would send a registered buyer an e-Arşiv: a wrong legal document, and one that cannot be taken back.
        if (header is not { Status: 0 })
            return Result.Failure<string?>(InvoicingErrors.PayFlexUnavailable);

        var counterparty = answer.Value.Customers?.FirstOrDefault(c =>
            c.IdentityNumber == identityNumber && c.IsExists
        );

        // Explicit: "no mailbox" is an answer, not a failure — the implicit conversion would make null one.
        return Result.Success(
            counterparty?.ReceiverAliasses?.Select(a => a.Alias).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a))
        );
    }

    public async Task<Result<PayFlexAnswer>> SendAsync(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        CancellationToken cancellationToken
    )
    {
        var answer = await CallAsync(
            credentials,
            "SendInvoices",
            service => service.SendInvoicesAsync(PayFlexContractMapper.ToSendRequest(credentials, invoice)),
            cancellationToken
        );
        if (answer.IsFailure)
            return Result.Failure<PayFlexAnswer>(answer.Error);

        var header = answer.Value.Header;
        var track = PayFlexContractMapper.Track(invoice.TrackNumber);
        var item =
            answer.Value.Items?.FirstOrDefault(i => i.TrackNumber == track) ?? answer.Value.Items?.FirstOrDefault();

        // The call itself refused: nothing was taken in — unless PayFlex says to try again, or had a system error, which
        // leave the invoice's fate to a later question.
        if (item is null)
        {
            return header is { Status: -1 } && header.ResponseCode is not SystemError
                ? Refusal(header.ResponseCode, header.Message)
                : new PayFlexAnswer(PayFlexOutcome.Unknown, Code: header?.ResponseCode, Reason: header?.Message);
        }

        return item.ResponseStatus switch
        {
            0 => new PayFlexAnswer(
                PayFlexOutcome.Accepted,
                item.InvoiceNumber.TrimToNull(),
                item.ReferenceNumber > 0 ? item.ReferenceNumber : null,
                item.ViewUrl.TrimToNull(),
                item.ResponseCode
            ),
            -1 when item.ResponseCode is not SystemError => Refusal(item.ResponseCode, item.ResponseDescription),
            _ => new PayFlexAnswer(PayFlexOutcome.Unknown, Code: item.ResponseCode, Reason: item.ResponseDescription),
        };
    }

    /// <summary>A send PayFlex refused, under the code that says whose fault it is (<see cref="PayFlexCodes.OfRefusal"/>).</summary>
    private static PayFlexAnswer Refusal(string? code, string? reason) =>
        new(PayFlexOutcome.Refused, Code: PayFlexCodes.OfRefusal(code, reason), Reason: reason);

    public async Task<Result<PayFlexAnswer>> InquireAsync(
        PayFlexCredentials credentials,
        Guid trackNumber,
        CancellationToken cancellationToken
    )
    {
        var answer = await CallAsync(
            credentials,
            "InvoiceInquiry",
            service =>
                service.InvoiceInquiryAsync(
                    new InvoiceInquiryRequest
                    {
                        Header = PayFlexContractMapper.Header(credentials),
                        UUID = trackNumber.ToString(),
                        OperationDirectionType = Outgoing,
                    }
                ),
            cancellationToken
        );
        if (answer.IsFailure)
            return Result.Failure<PayFlexAnswer>(answer.Error);

        var inquiry = answer.Value;
        var header = inquiry.Header;
        if (PayFlexCodes.WrongCredentials.Contains(header?.ResponseCode ?? string.Empty))
            return Result.Failure<PayFlexAnswer>(InvoicingErrors.PayFlexCredentialsRejected);
        if (NoSuchInvoice.Contains(header?.ResponseCode ?? string.Empty))
            return new PayFlexAnswer(PayFlexOutcome.NotFound, Code: header!.ResponseCode, Reason: header.Message);
        if (header is not { Status: 0 } && header?.ResponseCode != AlreadyInSystem)
            return new PayFlexAnswer(PayFlexOutcome.Unknown, Code: header?.ResponseCode, Reason: header?.Message);

        var number = inquiry.InvoiceNumber.TrimToNull();
        var viewUrl = inquiry.ViewUrl.TrimToNull();

        // The states alone — codes, no text — are what explain an invoice that stays sent and never completes.
        logger.LogInformation(
            "PayFlex InvoiceInquiry {TrackNumber}: invoice status {InvoiceStatus}, envelope status {EnvelopeStatus}, completed {IsCompleted}",
            trackNumber,
            inquiry.InvoiceStatus,
            inquiry.EnvelopeStatus,
            inquiry.IsCompleted
        );

        // InvoiceStatus: 1 error, 2 processing, 3 completed, 4 awaiting the buyer, 5 accepted, 6 rejected.
        var completed = inquiry.IsCompleted || inquiry.InvoiceStatus is 3 or 5;

        // "Already in the system", and nothing definitive beside it: the invoice is not taken for failed — that would let
        // the sale be invoiced twice — nor for delivered on PayFlex's word alone. It stays as it is, and is asked again.
        if (
            inquiry.InvoiceStatus is not (1 or 6)
            && !completed
            && AlreadyInSystemEnvelope.Contains(inquiry.EnvelopeStatus)
        )
        {
            logger.LogWarning(
                "PayFlex InvoiceInquiry {TrackNumber}: envelope status {EnvelopeStatus} says the document is already in the system; left as it is",
                trackNumber,
                inquiry.EnvelopeStatus
            );
            return new PayFlexAnswer(
                PayFlexOutcome.Unknown,
                number,
                Code: PayFlexCodes.OfEnvelope(inquiry.EnvelopeStatus)
            );
        }

        if (inquiry.InvoiceStatus is 1 or 6 || FailedEnvelope.Contains(inquiry.EnvelopeStatus))
        {
            return new PayFlexAnswer(
                PayFlexOutcome.Refused,
                number,
                Code: PayFlexCodes.OfEnvelope(inquiry.EnvelopeStatus),
                Reason: inquiry.EnvelopeStatusDescription.TrimToNull() ?? inquiry.InvoiceStatusDescription
            );
        }

        return completed
            ? new PayFlexAnswer(PayFlexOutcome.Delivered, number, ViewUrl: viewUrl)
            : new PayFlexAnswer(PayFlexOutcome.Accepted, number, ViewUrl: viewUrl);
    }

    public async Task<Result<byte[]>> DownloadPdfAsync(
        PayFlexCredentials credentials,
        Guid trackNumber,
        CancellationToken cancellationToken
    )
    {
        var answer = await CallAsync(
            credentials,
            "DownloadInvoice",
            service =>
                service.DownloadInvoiceAsync(
                    new DownloadInvoiceRequest
                    {
                        Header = PayFlexContractMapper.Header(credentials),
                        TrackNumber = PayFlexContractMapper.Track(trackNumber),
                        ViewContentType = PdfContent,
                    }
                ),
            cancellationToken
        );
        if (answer.IsFailure)
            return Result.Failure<byte[]>(answer.Error);

        if (PayFlexCodes.WrongCredentials.Contains(answer.Value.Header?.ResponseCode ?? string.Empty))
            return Result.Failure<byte[]>(InvoicingErrors.PayFlexCredentialsRejected);

        return PdfOf(answer.Value.ViewContent, InvoicingErrors.FileUnavailable);
    }

    public async Task<Result<byte[]>> PreviewPdfAsync(
        PayFlexCredentials credentials,
        PayFlexInvoice invoice,
        CancellationToken cancellationToken
    )
    {
        var answer = await CallAsync(
            credentials,
            "PreviewInvoice",
            service =>
                service.PreviewInvoiceAsync(PayFlexContractMapper.ToPreviewRequest(credentials, invoice, PdfContent)),
            cancellationToken
        );
        if (answer.IsFailure)
            return Result.Failure<byte[]>(answer.Error);

        var header = answer.Value.Header;
        if (PayFlexCodes.WrongCredentials.Contains(header?.ResponseCode ?? string.Empty))
            return Result.Failure<byte[]>(InvoicingErrors.PayFlexCredentialsRejected);

        // A refusal is what the send would be refused for, said before anything is issued — read as a refused send's is,
        // the account's fault named as such and PayFlex's words masked, and logged as nothing but its code.
        if (header is { Status: -1 } && header.ResponseCode is not SystemError)
            return Result.Failure<byte[]>(
                PayFlexCodes.ErrorOf(
                    PayFlexCodes.OfRefusal(header.ResponseCode, header.Message),
                    header.Message,
                    invoice.SenderAlias,
                    invoice.Prefix
                )
            );
        if (header is not { Status: 0 })
            return Result.Failure<byte[]>(InvoicingErrors.PayFlexUnavailable);

        return PdfOf(answer.Value.ViewContent, InvoicingErrors.PayFlexUnavailable);
    }

    /// <summary>
    /// Base64 of a PDF, or nothing usable — <paramref name="unusable"/>: a file that does not start as a PDF is not handed
    /// to a browser as one.
    /// </summary>
    private static Result<byte[]> PdfOf(string? content, Error unusable)
    {
        if (string.IsNullOrWhiteSpace(content))
            return Result.Failure<byte[]>(unusable);

        // Decoded once, at its own size: an invoice PDF is large enough that a second copy is a large-object allocation.
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(content);
        }
        catch (FormatException)
        {
            return Result.Failure<byte[]>(unusable);
        }

        return bytes.AsSpan().StartsWith("%PDF-"u8) ? bytes : Result.Failure<byte[]>(unusable);
    }

    /// <summary>
    /// One call on a fresh channel: closed after it, aborted after a failure. A fault, a timeout or a broken connection
    /// is <see cref="InvoicingErrors.PayFlexUnavailable"/> — logged with the operation and the exception type only.
    /// </summary>
    private async Task<Result<TResponse>> CallAsync<TResponse>(
        PayFlexCredentials credentials,
        string operation,
        Func<IClientInterfaceService, Task<TResponse>> call,
        CancellationToken cancellationToken
    )
        where TResponse : ResponseBase
    {
        cancellationToken.ThrowIfCancellationRequested();

        var service = channels.Open(credentials.Environment);
        var channel = (IClientChannel)service;
        try
        {
            var response = await call(service).WaitAsync(cancellationToken);
            channel.Close();

            if (response.Header is { Status: not 0 } header)
            {
                logger.LogInformation(
                    "PayFlex {Operation} answered {ResponseCode} (status {Status})",
                    operation,
                    header.ResponseCode,
                    header.Status
                );
            }

            return response;
        }
        catch (FaultException fault)
        {
            channel.Abort();
            // A fault's text is PayFlex's own and may echo what was sent — the buyer's identity among it — so only its
            // code is logged.
#pragma warning disable S6667
            logger.LogWarning("PayFlex {Operation} answered with fault {FaultCode}", operation, fault.Code?.Name);
#pragma warning restore S6667
            return Result.Failure<TResponse>(InvoicingErrors.PayFlexUnavailable);
        }
        catch (Exception exception) when (exception is CommunicationException or TimeoutException)
        {
            channel.Abort();
            // The type, never the exception: WCF writes the start of an unexpected reply into its message — PayFlex's
            // body, which may echo the buyer's identity back.
#pragma warning disable S6667
            logger.LogWarning("PayFlex {Operation} failed: {ExceptionType}", operation, exception.GetType().Name);
#pragma warning restore S6667
            return Result.Failure<TResponse>(InvoicingErrors.PayFlexUnavailable);
        }
        catch
        {
            channel.Abort();
            throw;
        }
    }
}
