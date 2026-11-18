using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Infrastructure.Services.Common;
using Microsoft.Extensions.Caching.Hybrid;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The ikas Admin API wire over a typed <see cref="HttpClient"/>: a client-credentials token per tenant, cached, and
/// GraphQL calls with it — every one inside the tenant's <see cref="IkasCallBudget"/>.
/// </summary>
/// <remarks>
/// <para><b>Three things about this wire, all verified live (2026-09-30).</b> An expired or refused token is
/// HTTP 200 with <c>errors[].extensions.code = LOGIN_REQUIRED</c>, not a 401. A malformed query is HTTP 400.
/// Money is a JSON float.</para>
/// <para><b>One retry, and only one kind.</b> An auth refusal evicts the tenant's token and tries once more with a
/// fresh one — that is a token that expired early, not an error. Everything else fails at once: ikas locks an
/// app out for an hour when more than a quarter of its calls in an hour fail, and a retry loop is how a tenant gets
/// there.</para>
/// <para><b>The token stays in this process</b>, in L1 only (<see cref="HybridCacheEntryFlags.DisableDistributedCache"/>),
/// so turning Redis on never writes a bearer token to it, keyed by <see cref="IkasCredentials.CacheScope"/> — the
/// tenant, and credentials that change on every connect — so no token is ever read across tenants or reconnects.</para>
/// </remarks>
internal sealed partial class IkasAdminApi(
    HttpClient httpClient,
    HybridCache cache,
    IkasCallBudget budget,
    IOptions<IkasOptions> options,
    ILogger<IkasAdminApi> logger
)
{
    /// <summary>GraphQL error codes that mean "this token is no good" — refresh once, then give up.</summary>
    private static readonly HashSet<string> AuthCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "LOGIN_REQUIRED",
        "UNAUTHENTICATED",
    };

    /// <summary>One call and one retry after a fresh token — never more: ikas blocks an app whose calls keep failing.</summary>
    private const int MaxAttempts = 2;

    private readonly IkasOptions _options = options.Value;

    /// <summary>A tenant's query, with its cached token, refreshed once if ikas says the token is no good.</summary>
    public async Task<Result<TData>> QueryAsync<TData>(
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
                credentials.ClientId,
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
    /// The counts an aliased-count document answers (<see cref="IkasGraphQlDocuments.CountOrders"/>,
    /// <see cref="IkasGraphQlDocuments.CountWords"/>): <paramref name="aliasPrefix"/>0 onwards, in order. A count ikas left
    /// unanswered is not a zero — the screen would show a figure nobody counted.
    /// </summary>
    public async Task<Result<int[]>> ReadCountsAsync(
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

    /// <summary>
    /// A fresh client-credentials token, never cached — for a pair still to be proved. Throws
    /// <see cref="IkasFaultException"/>, so the token cache's factory never keeps a failure.
    /// </summary>
    public async Task<string> RequestTokenAsync(
        string clientId,
        string clientSecret,
        CancellationToken cancellationToken
    )
    {
        using var turn = await budget.TakeTurnAsync(clientId, cancellationToken);
        if (!turn.IsAcquired)
        {
            LogOverBudget("token");
            throw new IkasFaultException(MarketplaceErrors.RateLimited);
        }

        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.TokenUrl)
            {
                Content = new FormUrlEncodedContent([
                    new("grant_type", "client_credentials"),
                    new("client_id", clientId),
                    new("client_secret", clientSecret),
                ]),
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

    /// <summary>
    /// One GraphQL POST with a token in hand. Reports an auth refusal separately, for the caller to decide on its one
    /// retry.
    /// </summary>
    /// <param name="clientId">The app the token belongs to — whose budget the call spends.</param>
    public async Task<(Result<TData> Result, bool AuthRejected)> PostAsync<TData>(
        string clientId,
        string token,
        string document,
        object variables,
        string operation,
        CancellationToken cancellationToken
    )
        where TData : class
    {
        using var turn = await budget.TakeTurnAsync(clientId, cancellationToken);
        if (!turn.IsAcquired)
        {
            LogOverBudget(operation);
            return (Result.Failure<TData>(MarketplaceErrors.RateLimited), false);
        }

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
    public static bool IsTransportFault(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or IOException or TaskCanceledException
        && ResultBoundary.IsFault(ex, cancellationToken);

    // ─── the tenant's token ─────────────────────────────────────────────────────

    private async Task<Result<string>> CachedTokenAsync(IkasCredentials credentials)
    {
        try
        {
            // CancellationToken.None: the fetch is shared by every caller waiting on this key, so the first one to
            // leave must not cancel it for the rest (same reasoning as CachedSubscriptionStatusService). The
            // HttpClient timeout still bounds it.
            return await cache.GetOrCreateAsync(
                TokenKey(credentials),
                (Api: this, Credentials: credentials),
                static async (state, token) =>
                    await state.Api.RequestTokenAsync(
                        state.Credentials.ClientId,
                        state.Credentials.ClientSecret,
                        token
                    ),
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

    /// <summary>
    /// Drops the tenant's cached token if it is still the one ikas refused. Calls read in parallel are refused
    /// together, and by the time the last of them gets here the first may have stored a fresh token — dropping that one
    /// would send every call behind it for a token of its own.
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

    private static string TokenKey(IkasCredentials credentials) => $"marketplace:ikas:token:{credentials.CacheScope}";

    private static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonDefaults.Web, cancellationToken);
    }

    // ─── logging: operation, status and ikas's error code only — never a token, a secret or a body ───

    [LoggerMessage(Level = LogLevel.Warning, Message = "ikas {Operation} unavailable (HTTP {Status})")]
    private partial void LogUnavailable(string operation, int? status, Exception? exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "ikas rejected {Operation} (HTTP {Status}, codes {Codes})")]
    private partial void LogRejected(string operation, int status, string codes);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "ikas {Operation} not sent — the tenant's call budget is spent and its queue is full"
    )]
    private partial void LogOverBudget(string operation);
}
