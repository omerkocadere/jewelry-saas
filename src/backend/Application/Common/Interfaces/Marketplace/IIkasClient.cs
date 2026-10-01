using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Common.Interfaces.Marketplace;

/// <summary>
/// The ikas Admin API (OAuth client credentials + GraphQL). Implemented in Infrastructure over a typed
/// <c>HttpClient</c>; every failure comes back as a <see cref="Result"/> carrying a <c>MarketplaceErrors</c> error.
/// </summary>
/// <remarks>
/// Nothing here retries a refused or malformed request: ikas blocks an app for an hour once a quarter of its
/// calls in an hour fail, and a retry loop is how a shop would get there.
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

    /// <summary>How many orders each period holds — one count per period, in the order asked, from a single call.</summary>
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
