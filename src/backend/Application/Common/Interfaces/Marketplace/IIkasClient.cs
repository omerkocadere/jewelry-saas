using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Common.Interfaces.Marketplace;

/// <summary>
/// The ikas Admin API (OAuth client credentials + GraphQL). Implemented in Infrastructure over a typed
/// <c>HttpClient</c>; every failure comes back as a <see cref="Result"/> carrying a <c>MarketplaceErrors</c> error.
/// </summary>
/// <remarks>
/// <para>One retry, and only for an expired token: ikas refusing the shop's token drops it and repeats the call
/// once with a fresh one. Nothing else is retried — not a throttled call, not a malformed one: ikas blocks an app
/// for an hour once a quarter of its calls in an hour fail, and a retry loop is how a shop would get there.</para>
/// <para>Every call to ikas spends the shop's budget there (50 in ten seconds, per app), and this side keeps under
/// it: a burst past it waits its turn rather than being refused by ikas — a refusal counts as a failure.</para>
/// </remarks>
public interface IIkasClient
{
    /// <summary>
    /// Takes a fresh token with these credentials and reads one order — proving both that ikas accepts them and
    /// that the app may read orders. Caches nothing: a typo on the connect form must not leave a token behind.
    /// </summary>
    Task<Result> VerifyCredentialsAsync(string clientId, string clientSecret, CancellationToken cancellationToken);

    /// <summary>One page of the shop's orders, ikas's own paging or — for a search, which is ranked — this side's.</summary>
    Task<Result<IkasOrderList>> ListOrdersAsync(
        IkasCredentials credentials,
        IkasOrderSearch search,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// How many orders each period holds — one count per period, in the order asked, each the list that period opens.
    /// One call for every period; a search of several words, which ikas cannot count, reads its matches once across
    /// every period instead — a count of its words and up to ten pages — and counts them here.
    /// </summary>
    Task<Result<IkasOrderCountsDto>> CountOrdersAsync(
        IkasCredentials credentials,
        IkasOrderCountSearch search,
        CancellationToken cancellationToken
    );

    Task<Result<IkasOrderDetailDto>> GetOrderAsync(
        IkasCredentials credentials,
        string orderId,
        CancellationToken cancellationToken
    );

    Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(
        IkasCredentials credentials,
        string orderId,
        string invoiceId,
        CancellationToken cancellationToken
    );
}
