using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Infrastructure.Services.Common;
using Microsoft.Extensions.Caching.Hybrid;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The ikas Admin API over a typed <see cref="HttpClient"/>: a client-credentials token per shop, cached, and
/// GraphQL reads with it. See <see cref="IIkasClient"/>.
/// </summary>
/// <remarks>
/// <para><b>Three things about this wire, all verified live (2026-09-30).</b> An expired or refused token is
/// HTTP 200 with <c>errors[].extensions.code = LOGIN_REQUIRED</c>, not a 401. A malformed query is HTTP 400.
/// Money is a JSON float.</para>
/// <para><b>One retry, and only one kind.</b> An auth refusal evicts the shop's token and tries once more with a
/// fresh one — that is a token that expired early, not an error. Everything else fails at once: ikas locks an
/// app out for an hour when more than a quarter of its calls in an hour fail, and a retry loop is how a shop gets
/// there.</para>
/// <para><b>What is kept stays in this process.</b> A shop's token, and a search's ranked rows for the pages after its
/// first, are cached in L1 only (<see cref="HybridCacheEntryFlags.DisableDistributedCache"/>), so turning Redis on never
/// writes a bearer token or a customer's name to it. Every key carries <see cref="IkasCredentials.CacheScope"/> — the
/// shop, and credentials that change on every connect — so nothing is ever read across shops or reconnects.</para>
/// </remarks>
internal sealed partial class IkasClient(
    HttpClient httpClient,
    HybridCache cache,
    IOptions<IkasOptions> options,
    ILogger<IkasClient> logger
) : IIkasClient
{
    /// <summary>GraphQL error codes that mean "this token is no good" — refresh once, then give up.</summary>
    private static readonly HashSet<string> AuthCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "LOGIN_REQUIRED",
        "UNAUTHENTICATED",
    };

    private readonly IkasOptions _options = options.Value;

    // ─── IIkasClient ──────────────────────────────────────────────────────────

    public async Task<Result> VerifyCredentialsAsync(
        string clientId,
        string clientSecret,
        CancellationToken cancellationToken
    )
    {
        string token;
        try
        {
            token = await RequestTokenAsync(clientId, clientSecret, cancellationToken);
        }
        catch (IkasFaultException fault)
        {
            return Result.Failure(
                fault.Error == MarketplaceErrors.CredentialsRejected ? MarketplaceErrors.InvalidCredentials : fault.Error
            );
        }

        // A token proves the credentials; one order proves the app may read orders. That read refused — not throttled,
        // not unreachable — is the app's access, which only the owner can grant, in the ikas admin panel.
        var (result, authRejected) = await PostAsync<ListOrderData>(
            token,
            IkasGraphQlDocuments.ListOrders,
            ListVariables(period: null, packageStatus: null, search: null, page: 1, pageSize: 1),
            "verify",
            cancellationToken
        );

        if (authRejected)
            return Result.Failure(MarketplaceErrors.InvalidCredentials);
        if (result.IsSuccess)
            return Result.Success();
        return Result.Failure(
            result.Error == MarketplaceErrors.RequestRejected ? MarketplaceErrors.OrdersNotReadable : result.Error
        );
    }

    public async Task<Result<IkasOrderList>> ListOrdersAsync(
        IkasCredentials credentials,
        IkasOrderSearch search,
        CancellationToken cancellationToken
    )
    {
        var text = IkasSearchText.Parse(search.Search);

        // A search is ranked — the order whose number was typed first — so every match is read, and the page and the
        // total are taken from them here. Without one, ikas pages the list itself.
        if (text is not null)
        {
            var read = await RankedRowsAsync(
                new Scope(credentials, search.Period, search.PackageStatus),
                text,
                fresh: search.Page == 1,
                cancellationToken
            );
            if (read.IsFailure)
                return Result.Failure<IkasOrderList>(read.Error);

            var rows = read.Value.Rows;
            return new IkasOrderList(
                [.. rows.Skip((search.Page - 1) * search.PageSize).Take(search.PageSize)],
                rows.Count,
                search.Page,
                search.PageSize,
                read.Value.ScanLimit
            );
        }

        var result = await QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.ListOrders,
            ListVariables(search.Period, search.PackageStatus, search: null, search.Page, search.PageSize),
            "listOrders",
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<IkasOrderList>(result.Error);

        var page = result.Value.ListOrder;
        return new IkasOrderList(
            [.. (page?.Data ?? []).Select(IkasOrderMapper.ToListItem)],
            page?.Count ?? 0,
            search.Page,
            search.PageSize,
            searchScanLimit: null
        );
    }

    /// <summary>A search's row, saying where it matched when the row cannot show it.</summary>
    private static IkasOrderListItemDto Found(WireOrder order, IkasSearchText text)
    {
        var item = IkasOrderMapper.ToListItem(order);
        return item with
        {
            MatchedOn = text.HiddenMatch(item.OrderNumber, item.CustomerName, item.CustomerPhone, item.CustomerEmail),
        };
    }

    /// <summary>
    /// A search's every match as the rows the list shows, best first — the reading its pages are cut from.
    /// </summary>
    /// <remarks>
    /// Sealed and <see cref="ImmutableObjectAttribute">immutable</see>, so HybridCache keeps this instance rather than a
    /// serialized copy: the broadest reading is two thousand rows, past the payload size it would serialize.
    /// </remarks>
    [ImmutableObject(true)]
    private sealed record RankedRows(IReadOnlyList<IkasOrderListItemDto> Rows, int? ScanLimit);

    /// <summary>
    /// A search's rows. The first page reads ikas — it is the question asked, or a refresh — and keeps that reading for
    /// <see cref="IkasOptions.SearchLifetime"/>; the pages after it are cut from the reading, so paging through a search,
    /// or scrolling it on a phone, costs ikas nothing. A later page that finds no reading makes one. A failure is never
    /// kept: the factory throws it rather than returning it.
    /// </summary>
    private async Task<Result<RankedRows>> RankedRowsAsync(
        Scope scope,
        IkasSearchText text,
        bool fresh,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await cache.GetOrCreateAsync(
                SearchKey(scope, text),
                (Client: this, Scope: scope, Text: text),
                static async (state, token) =>
                {
                    var matches = await state.Client.MatchingOrdersAsync(state.Scope, state.Text, token);
                    return matches.IsSuccess
                        ? new RankedRows([.. matches.Value.Orders.Select(o => Found(o, state.Text))], matches.Value.ScanLimit)
                        : throw new IkasFaultException(matches.Error);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = _options.SearchLifetime,
                    LocalCacheExpiration = _options.SearchLifetime,
                    Flags = fresh
                        ? HybridCacheEntryFlags.DisableDistributedCache | HybridCacheEntryFlags.DisableLocalCacheRead
                        : HybridCacheEntryFlags.DisableDistributedCache,
                },
                cancellationToken: cancellationToken
            );
        }
        catch (IkasFaultException fault)
        {
            return Result.Failure<RankedRows>(fault.Error);
        }
    }

    /// <summary>One shop's question: its days, its parcel state and its words, folded — never another shop's or period's.</summary>
    private static string SearchKey(Scope scope, IkasSearchText text) =>
        $"marketplace:ikas:search:{scope.Credentials.CacheScope}:{scope.Period.From.ToUnixTimeMilliseconds()}"
        + $":{scope.Period.To.ToUnixTimeMilliseconds()}:{scope.PackageStatus}:{string.Join(' ', text.Words)}";

    public async Task<Result<IkasOrderCountsDto>> CountOrdersAsync(
        IkasCredentials credentials,
        IkasOrderCountSearch search,
        CancellationToken cancellationToken
    )
    {
        var text = IkasSearchText.Parse(search.Search);

        // Several words cannot be counted by ikas. One fetch across every period, then each period counted here — the
        // same matches the list would page through, so a period's figure is the list it opens.
        if (text is { NeedsLocalMatch: true })
        {
            var across = new IkasOrderPeriod(search.Periods.Min(p => p.From), search.Periods.Max(p => p.To));
            var matches = await MatchingOrdersAsync(new Scope(credentials, across, search.PackageStatus), text, cancellationToken);
            if (matches.IsFailure)
                return Result.Failure<IkasOrderCountsDto>(matches.Error);

            var placed = matches.Value.Orders.Select(o => IkasOrderMapper.Instant(o.OrderedAt)).ToList();
            return new IkasOrderCountsDto(
                [.. search.Periods.Select(p => placed.Count(at => at >= p.From && at < p.To))],
                matches.Value.ScanLimit
            );
        }

        var variables = new Dictionary<string, object?>
        {
            ["orderPackageStatus"] = PackageStatusFilter(search.PackageStatus),
            ["search"] = text?.Words[0],
        };
        for (var i = 0; i < search.Periods.Count; i++)
            variables[$"p{i}"] = OrderedAt(search.Periods[i]);

        var counts = await ReadCountsAsync(
            credentials,
            IkasGraphQlDocuments.CountOrders(search.Periods.Count),
            variables,
            "p",
            search.Periods.Count,
            "countOrders",
            cancellationToken
        );
        return counts.IsFailure
            ? Result.Failure<IkasOrderCountsDto>(counts.Error)
            : new IkasOrderCountsDto(counts.Value, SearchScanLimit: null);
    }

    public async Task<Result<IkasOrderDetailDto>> GetOrderAsync(
        IkasCredentials credentials,
        string orderId,
        CancellationToken cancellationToken
    )
    {
        var result = await QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.GetOrder,
            new { id = orderId },
            "getOrder",
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<IkasOrderDetailDto>(result.Error);

        return OrderIn(result.Value, orderId) is { } order
            ? IkasOrderMapper.ToDetail(order)
            : Result.Failure<IkasOrderDetailDto>(MarketplaceErrors.OrderNotFound);
    }

    /// <summary>The order asked for by id — never another one ikas returned in its place.</summary>
    private static WireOrder? OrderIn(ListOrderData data, string orderId) =>
        data.ListOrder?.Data?.FirstOrDefault(o => o.Id == orderId);

    public async Task<Result<IkasInvoiceFile>> DownloadInvoiceAsync(
        IkasCredentials credentials,
        string orderId,
        string invoiceId,
        CancellationToken cancellationToken
    )
    {
        // The order's invoices first: they prove the invoice is this order's, and name the file.
        var read = await QueryAsync<ListOrderData>(
            credentials,
            IkasGraphQlDocuments.OrderInvoices,
            new { id = orderId },
            "orderInvoices",
            cancellationToken
        );
        if (read.IsFailure)
            return Result.Failure<IkasInvoiceFile>(read.Error);

        if (OrderIn(read.Value, orderId) is not { } order)
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.OrderNotFound);

        var invoice = order.Invoices?.FirstOrDefault(i => i.Id == invoiceId);
        if (invoice is null)
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.InvoiceNotFound);

        var download = await QueryAsync<DownloadInvoiceData>(
            credentials,
            IkasGraphQlDocuments.DownloadInvoice,
            new { input = new { orderId, invoiceId } },
            "downloadInvoice",
            cancellationToken
        );
        if (download.IsFailure)
            return Result.Failure<IkasInvoiceFile>(download.Error);

        // ikas's docs do not say whether this is a URL or the file itself; both are handled.
        var value = download.Value.DownloadOrderInvoice?.Trim();
        if (string.IsNullOrEmpty(value))
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.InvoiceFileUnavailable);

        var content = Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? await FetchInvoiceAsync(uri, cancellationToken)
            : DecodeBase64(value);

        if (content is null || !IsPdf(content))
            return Result.Failure<IkasInvoiceFile>(MarketplaceErrors.InvoiceFileUnavailable);

        return new IkasInvoiceFile(content, FileName(invoice.InvoiceNumber ?? invoice.Id));
    }

    // ─── the wire ─────────────────────────────────────────────────────────────

    /// <summary>A shop's query, with its cached token, refreshed once if ikas says the token is no good.</summary>
    private async Task<Result<TData>> QueryAsync<TData>(
        IkasCredentials credentials,
        string document,
        object variables,
        string operation,
        CancellationToken cancellationToken
    )
        where TData : class
    {
        // The first refusal may be a token ikas expired early; a second one is the credentials themselves.
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var token = await CachedTokenAsync(credentials);
            if (token.IsFailure)
                return Result.Failure<TData>(token.Error);

            var (result, authRejected) = await PostAsync<TData>(
                token.Value,
                document,
                variables,
                operation,
                cancellationToken
            );
            if (!authRejected)
                return result;

            await EvictTokenAsync(credentials, token.Value);
        }

        return Result.Failure<TData>(MarketplaceErrors.CredentialsRejected);
    }

    /// <summary>
    /// Drops the shop's cached token if it is still the one ikas refused. Calls read in parallel are refused together,
    /// and by the time the last of them gets here the first may have stored a fresh token — dropping that one would send
    /// every call behind it for a token of its own.
    /// </summary>
    private async Task EvictTokenAsync(IkasCredentials credentials, string refused)
    {
        var key = TokenKey(credentials);
        var cached = await cache.GetOrCreateAsync(
            key,
            static _ => ValueTask.FromResult<string?>(null),
            PeekOnly,
            cancellationToken: CancellationToken.None
        );
        if (cached == refused)
            await cache.RemoveAsync(key, CancellationToken.None);
    }

    /// <summary>What the cache holds, and nothing else: no fetch on a miss, no write.</summary>
    private static readonly HybridCacheEntryOptions PeekOnly = new()
    {
        Flags =
            HybridCacheEntryFlags.DisableUnderlyingData
            | HybridCacheEntryFlags.DisableLocalCacheWrite
            | HybridCacheEntryFlags.DisableDistributedCache,
    };

    /// <summary>One call and one retry after a fresh token — never more: ikas blocks an app whose calls keep failing.</summary>
    private const int MaxAttempts = 2;

    private async Task<Result<string>> CachedTokenAsync(IkasCredentials credentials)
    {
        try
        {
            // CancellationToken.None: the fetch is shared by every caller waiting on this key, so the first one to
            // leave must not cancel it for the rest (same reasoning as CachedSubscriptionStatusService). The
            // HttpClient timeout still bounds it.
            return await cache.GetOrCreateAsync(
                TokenKey(credentials),
                (Client: this, Credentials: credentials),
                static async (state, token) =>
                    await state.Client.RequestTokenAsync(state.Credentials.ClientId, state.Credentials.ClientSecret, token),
                new HybridCacheEntryOptions
                {
                    Expiration = _options.TokenLifetime,
                    LocalCacheExpiration = _options.TokenLifetime,
                    Flags = HybridCacheEntryFlags.DisableDistributedCache,
                },
                cancellationToken: CancellationToken.None
            );
        }
        catch (IkasFaultException fault)
        {
            // Thrown rather than returned inside the factory, so a refusal is never cached.
            return Result.Failure<string>(fault.Error);
        }
    }

    private static string TokenKey(IkasCredentials credentials) => $"marketplace:ikas:token:{credentials.CacheScope}";

    /// <summary>A fresh client-credentials token. Throws <see cref="IkasFaultException"/> so the cache never keeps a failure.</summary>
    private async Task<string> RequestTokenAsync(string clientId, string clientSecret, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.TokenUrl)
            {
                Content = new FormUrlEncodedContent(
                    [
                        new("grant_type", "client_credentials"),
                        new("client_id", clientId),
                        new("client_secret", clientSecret),
                    ]
                ),
            };
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (IsTransportFault(ex, cancellationToken))
        {
            LogUnavailable("token", null, ex);
            throw new IkasFaultException(MarketplaceErrors.Unavailable);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new IkasFaultException(MarketplaceErrors.RateLimited);
            if ((int)response.StatusCode >= 500)
            {
                LogUnavailable("token", (int)response.StatusCode, null);
                throw new IkasFaultException(MarketplaceErrors.Unavailable);
            }
            if (!response.IsSuccessStatusCode)
                throw new IkasFaultException(MarketplaceErrors.CredentialsRejected);

            IkasTokenResponse? body;
            try
            {
                body = await ReadJsonAsync<IkasTokenResponse>(response, cancellationToken);
            }
            catch (JsonException ex)
            {
                // A page where the token should be — a maintenance page, a proxy in front of ikas — is ikas being down,
                // not the credentials being wrong.
                LogUnavailable("token", (int)response.StatusCode, ex);
                throw new IkasFaultException(MarketplaceErrors.Unavailable);
            }

            if (string.IsNullOrEmpty(body?.AccessToken))
                throw new IkasFaultException(MarketplaceErrors.CredentialsRejected);

            return body.AccessToken;
        }
    }

    /// <summary>One GraphQL POST. Reports an auth refusal separately, for the caller to decide on its one retry.</summary>
    private async Task<(Result<TData> Result, bool AuthRejected)> PostAsync<TData>(
        string token,
        string document,
        object variables,
        string operation,
        CancellationToken cancellationToken
    )
        where TData : class
    {
        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.GraphQlUrl)
            {
                Content = JsonContent.Create(new { query = document, variables }, options: JsonDefaults.Web),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (IsTransportFault(ex, cancellationToken))
        {
            LogUnavailable(operation, null, ex);
            return (Result.Failure<TData>(MarketplaceErrors.Unavailable), false);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return (Result.Failure<TData>(MarketplaceErrors.CredentialsRejected), true);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return (Result.Failure<TData>(MarketplaceErrors.RateLimited), false);
            if (status >= 500)
            {
                LogUnavailable(operation, status, null);
                return (Result.Failure<TData>(MarketplaceErrors.Unavailable), false);
            }

            GraphQlEnvelope<TData>? envelope;
            try
            {
                envelope = await ReadJsonAsync<GraphQlEnvelope<TData>>(response, cancellationToken);
            }
            catch (JsonException)
            {
                LogRejected(operation, status, "UNPARSEABLE");
                return (Result.Failure<TData>(MarketplaceErrors.RequestRejected), false);
            }

            if (envelope?.Errors is { Count: > 0 } errors)
            {
                var codes = errors.Select(e => e.Extensions?.Code ?? e.Message ?? "UNKNOWN").ToList();
                if (codes.Any(AuthCodes.Contains))
                    return (Result.Failure<TData>(MarketplaceErrors.CredentialsRejected), true);

                LogRejected(operation, status, string.Join(",", codes.Distinct()));
                return (Result.Failure<TData>(MarketplaceErrors.RequestRejected), false);
            }

            if (!response.IsSuccessStatusCode || envelope?.Data is null)
            {
                LogRejected(operation, status, "NO_DATA");
                return (Result.Failure<TData>(MarketplaceErrors.RequestRejected), false);
            }

            return (envelope.Data, false);
        }
    }

    /// <summary>A refused or dropped connection, or a timeout — never the caller giving up.</summary>
    private static bool IsTransportFault(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or IOException or TaskCanceledException && ResultBoundary.IsFault(ex, cancellationToken);

    /// <param name="search">One folded word of an <see cref="IkasSearchText"/>, or null.</param>
    private static object ListVariables(IkasOrderPeriod? period, string? packageStatus, string? search, int page, int pageSize) =>
        new
        {
            pagination = new { page, limit = pageSize },
            orderedAt = period is null ? null : OrderedAt(period),
            orderPackageStatus = PackageStatusFilter(packageStatus),
            search,
            sort = "-orderedAt",
        };

    /// <summary>Half-open: [gte, lt). ikas timestamps are epoch milliseconds.</summary>
    private static object OrderedAt(IkasOrderPeriod period) =>
        new { gte = period.From.ToUnixTimeMilliseconds(), lt = period.To.ToUnixTimeMilliseconds() };

    private static object? PackageStatusFilter(string? packageStatus) => packageStatus is null ? null : new { eq = packageStatus };

    /// <summary>The most ikas hands back in one call.</summary>
    private const int IkasPageLimit = 200;

    /// <summary>
    /// The pages one search of several words may read — each a call against the app's budget at ikas, which blocks an
    /// app that makes too many. 2,000 matches of the rarest word: only a search whose every word is in thousands of
    /// orders gets there, and then the result says where it stopped.
    /// </summary>
    private const int MaxScannedPages = 10;

    /// <summary>What every read of one search shares: whose orders, over which days, in which parcel state.</summary>
    private sealed record Scope(IkasCredentials Credentials, IkasOrderPeriod Period, string? PackageStatus);

    /// <summary>The orders a search found, best match first.</summary>
    /// <param name="ScanLimit">Null when every match of the word ikas was asked for was read; else how many were.</param>
    private sealed record SearchMatches(List<WireOrder> Orders, int? ScanLimit);

    /// <summary>
    /// The orders that carry every typed word, best match first. ikas is asked for one word — of several, the one in the
    /// fewest orders, counted first in one call (<see cref="IkasSearchText.CountedWords"/>), so "gmail ayse" reads the few
    /// Ayşes rather than hundreds of gmail addresses — and every page of it is read; the other words are matched here, and
    /// a counted word in no order ends the search. Then the order whose number was typed leads, as
    /// <see cref="IkasSearchText.Rank"/> says, newest first within each rank.
    /// </summary>
    private async Task<Result<SearchMatches>> MatchingOrdersAsync(
        Scope scope,
        IkasSearchText text,
        CancellationToken cancellationToken
    )
    {
        var sent = text.Words[0];
        int? total = null;
        if (text.NeedsLocalMatch)
        {
            var counted = await CountWordsAsync(scope, text, cancellationToken);
            if (counted.IsFailure)
                return Result.Failure<SearchMatches>(counted.Error);

            var (rarest, count) = counted.Value.MinBy(word => word.Count);
            if (count == 0)
                return new SearchMatches([], ScanLimit: null);
            (sent, total) = (rarest, count);
        }

        var read = await ReadEveryPageAsync(scope, sent, total, cancellationToken);
        if (read.IsFailure)
            return Result.Failure<SearchMatches>(read.Error);

        var ranked = read
            .Value.Orders.Select(o =>
                (
                    Order: o,
                    Rank: text.Rank(
                        sent,
                        o.OrderNumber,
                        $"{o.Customer?.FullName} {o.BillingAddress?.FirstName} {o.BillingAddress?.LastName} {o.BillingAddress?.Company}",
                        o.Customer?.Email,
                        o.Customer?.Phone
                    )
                )
            )
            .Where(match => match.Rank is not null)
            // OrderBy is stable: within a rank the orders keep ikas's newest-first.
            .OrderBy(match => match.Rank)
            .Select(match => match.Order)
            .ToList();

        return new SearchMatches(ranked, read.Value.ScanLimit);
    }

    /// <summary>
    /// Every page ikas holds for one word, newest first, up to <see cref="MaxScannedPages"/>, asked for at once — ten pages
    /// one after another would keep the screen waiting. How many there are is <paramref name="total"/> when the word was
    /// counted already; else the first page says, and the rest follow it.
    /// </summary>
    private async Task<Result<SearchMatches>> ReadEveryPageAsync(
        Scope scope,
        string word,
        int? total,
        CancellationToken cancellationToken
    )
    {
        WireOrderPage? first = null;
        if (total is null)
        {
            var firstRead = await ReadPageAsync(scope, word, page: 1, cancellationToken);
            if (firstRead.IsFailure)
                return Result.Failure<SearchMatches>(firstRead.Error);

            first = firstRead.Value;
            total = first?.Count ?? 0;
        }

        var pages = Math.Min((total.Value + IkasPageLimit - 1) / IkasPageLimit, MaxScannedPages);
        var next = first is null ? 1 : 2;
        var rest = await Task.WhenAll(
            Enumerable
                .Range(next, Math.Max(0, pages - next + 1))
                .Select(page => ReadPageAsync(scope, word, page, cancellationToken))
        );

        var orders = new List<WireOrder>(first?.Data ?? []);
        foreach (var page in rest)
        {
            if (page.IsFailure)
                return Result.Failure<SearchMatches>(page.Error);
            orders.AddRange(page.Value?.Data ?? []);
        }

        // An order placed while the pages were read shifts them by one; never list the same order twice.
        return new SearchMatches(
            [.. orders.DistinctBy(o => o.Id)],
            total > MaxScannedPages * IkasPageLimit ? MaxScannedPages * IkasPageLimit : null
        );
    }

    private async Task<Result<WireOrderPage?>> ReadPageAsync(
        Scope scope,
        string word,
        int page,
        CancellationToken cancellationToken
    )
    {
        var result = await QueryAsync<ListOrderData>(
            scope.Credentials,
            IkasGraphQlDocuments.ListOrders,
            ListVariables(scope.Period, scope.PackageStatus, word, page, IkasPageLimit),
            "searchOrders",
            cancellationToken
        );
        return result.IsFailure ? Result.Failure<WireOrderPage?>(result.Error) : result.Value.ListOrder;
    }

    /// <summary>
    /// How many orders each counted word is found in, over the search's days and parcel state — one call, with a search
    /// at ikas for each word, which is why only <see cref="IkasSearchText.CountedWords"/> are counted.
    /// </summary>
    private async Task<Result<List<(string Word, int Count)>>> CountWordsAsync(
        Scope scope,
        IkasSearchText text,
        CancellationToken cancellationToken
    )
    {
        var words = text.CountedWords;
        var variables = new Dictionary<string, object?>
        {
            ["orderedAt"] = OrderedAt(scope.Period),
            ["orderPackageStatus"] = PackageStatusFilter(scope.PackageStatus),
        };
        for (var i = 0; i < words.Count; i++)
            variables[$"w{i}"] = words[i];

        var counts = await ReadCountsAsync(
            scope.Credentials,
            IkasGraphQlDocuments.CountWords(words.Count),
            variables,
            "w",
            words.Count,
            "countWords",
            cancellationToken
        );
        return counts.IsFailure
            ? Result.Failure<List<(string Word, int Count)>>(counts.Error)
            : words.Zip(counts.Value).ToList();
    }

    /// <summary>
    /// The counts an aliased-count document answers (<see cref="IkasGraphQlDocuments.CountOrders"/>,
    /// <see cref="IkasGraphQlDocuments.CountWords"/>): <paramref name="aliasPrefix"/>0 onwards, in order. A count ikas left
    /// unanswered is not a zero — the screen would show a figure nobody counted.
    /// </summary>
    private async Task<Result<int[]>> ReadCountsAsync(
        IkasCredentials credentials,
        string document,
        Dictionary<string, object?> variables,
        string aliasPrefix,
        int count,
        string operation,
        CancellationToken cancellationToken
    )
    {
        var result = await QueryAsync<Dictionary<string, WireOrderCount?>>(
            credentials,
            document,
            variables,
            operation,
            cancellationToken
        );
        if (result.IsFailure)
            return Result.Failure<int[]>(result.Error);

        var counts = new int[count];
        for (var i = 0; i < count; i++)
        {
            if (!result.Value.TryGetValue($"{aliasPrefix}{i}", out var answered) || answered is null)
            {
                LogRejected(operation, (int)HttpStatusCode.OK, "MISSING_COUNT");
                return Result.Failure<int[]>(MarketplaceErrors.RequestRejected);
            }

            counts[i] = answered.Count;
        }

        return counts;
    }

    private static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonDefaults.Web, cancellationToken);
    }

    // ─── invoice file ─────────────────────────────────────────────────────────

    /// <summary>
    /// Fetches an invoice URL ikas handed back — only over https, only on one of ikas's own hosts, never with the
    /// shop's token, and never more than <see cref="IkasOptions.MaxInvoiceBytes"/>. A redirect is followed here, not
    /// by the handler (which is registered not to), so every hop passes the same host check as the first.
    /// </summary>
    private async Task<byte[]?> FetchInvoiceAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            for (var hop = 0; hop <= MaxInvoiceRedirects; hop++)
            {
                if (uri.Scheme != Uri.UriSchemeHttps || !IsAllowedInvoiceHost(uri.Host))
                {
                    LogInvoiceHostRefused(uri.Host);
                    return null;
                }

                using var response = await httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (IsRedirect(response.StatusCode) && response.Headers.Location is { } location)
                {
                    uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                    continue;
                }

                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > _options.MaxInvoiceBytes)
                    return null;

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
                {
                    if (buffer.Length + read > _options.MaxInvoiceBytes)
                        return null;
                    await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
                }

                return buffer.ToArray();
            }

            return null;
        }
        catch (Exception ex) when (IsTransportFault(ex, cancellationToken))
        {
            LogUnavailable("invoiceFile", null, ex);
            return null;
        }
    }

    /// <summary>A file host bouncing to its CDN takes one hop, two at most; more than this is a loop or a detour.</summary>
    private const int MaxInvoiceRedirects = 3;

    private static bool IsRedirect(HttpStatusCode status) => (int)status is >= 300 and < 400;

    private bool IsAllowedInvoiceHost(string host) =>
        _options.InvoiceHostSuffixes.Any(suffix =>
            host.Equals(suffix, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase)
        );

    private byte[]? DecodeBase64(string value)
    {
        // A data URL ("data:application/pdf;base64,…") or the bare base64.
        var comma = value.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? value.IndexOf(',') : -1;
        var payload = comma >= 0 ? value[(comma + 1)..] : value;
        if (payload.Length > _options.MaxInvoiceBytes / 3 * 4 + 4)
            return null;

        var bytes = new byte[payload.Length];
        return Convert.TryFromBase64String(payload, bytes, out var written) ? bytes[..written] : null;
    }

    private static bool IsPdf(byte[] content) => content.AsSpan().StartsWith("%PDF-"u8);

    /// <summary>The invoice number as a file name, with anything a file system or a header could choke on replaced.</summary>
    private static string FileName(string invoiceNumber)
    {
        var safe = new StringBuilder(invoiceNumber.Length);
        foreach (var c in invoiceNumber)
            safe.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        return (safe.Length > 0 ? safe.ToString() : "invoice") + ".pdf";
    }

    // ─── logging: operation, status and ikas's error code only — never a token, a secret or a body ───

    [LoggerMessage(Level = LogLevel.Warning, Message = "ikas {Operation} unavailable (HTTP {Status})")]
    private partial void LogUnavailable(string operation, int? status, Exception? exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "ikas rejected {Operation} (HTTP {Status}, codes {Codes})")]
    private partial void LogRejected(string operation, int status, string codes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ikas invoice URL on host {Host} refused — not an allowed invoice host")]
    private partial void LogInvoiceHostRefused(string host);
}
