using System.Globalization;
using System.Threading.RateLimiting;
using KuyumSmart.Domain.Products;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Extensions;

public static class RateLimitingExtensions
{
    /// <summary>
    /// Registers the global limiter and the named policies in <see cref="RateLimitPolicies"/>, sized by the validated
    /// <see cref="RateLimitingOptions"/>. No queuing anywhere: a request over budget fails at once with 429.
    /// </summary>
    /// <remarks>
    /// Every limiter is a token bucket that refills one permit every <c>Window / PermitLimit</c> — the budget sustained,
    /// a burst of at most <c>PermitLimit</c> — because it is the one shape that does both of these:
    /// <list type="bullet">
    /// <item>It tells the caller when to come back. A rejected token-bucket lease carries <c>RetryAfter</c> of one refill
    /// interval. A sliding window never sets <c>RetryAfter</c> at all, and a fixed window always reports the whole
    /// window — an hour on registration — however little of it is left.</item>
    /// <item>It has no window edge. A fixed window admits a full budget at the end of one window and another at the start
    /// of the next: double the limit within a second, which is exactly what a brute-force script times for.</item>
    /// </list>
    /// </remarks>
    public static IServiceCollection AddRateLimiting(this IServiceCollection services)
    {
        services
            .AddOptions<RateLimitingOptions>()
            .BindConfiguration(RateLimitingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter();
        services
            .AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((options, limits) => ConfigureLimiters(options, limits.Value));

        return services;
    }

    private static void ConfigureLimiters(RateLimiterOptions options, RateLimitingOptions limits)
    {
        // Runs first on every endpoint; a named policy chains on top and both must admit the request. Signed-in traffic
        // is bucketed per user, anonymous traffic per client network (an IPv4 address, or an IPv6 /64). Static SPA
        // assets never reach here (UseStaticFiles short-circuits earlier), and an SSE stream takes a single permit when
        // it opens, so open streams don't drain the budget.
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            TokenBucket(
                context.User.GetUserId() is int userId ? $"user:{userId}" : $"ip:{context.GetClientNetwork()}",
                limits.Global
            )
        );

        options.AddPolicy(RateLimitPolicies.Login, context => TokenBucket(context.GetClientNetwork(), limits.Login));
        options.AddPolicy(
            RateLimitPolicies.Register,
            context => TokenBucket(context.GetClientNetwork(), limits.Register)
        );
        options.AddPolicy(RateLimitPolicies.PublicScan, context => ScanBucket(context, limits));
        options.AddPolicy(
            RateLimitPolicies.PublicImage,
            context => TokenBucket(context.GetClientNetwork(), limits.PublicImage)
        );
        options.AddPolicy(
            RateLimitPolicies.PriceScreenCode,
            context => TokenBucket(context.GetClientNetwork(), limits.PriceScreenCode)
        );
        options.AddPolicy(
            RateLimitPolicies.PriceScreenClaim,
            context =>
                TokenBucket(
                    context.User.GetUserId() is int userId ? $"user:{userId}" : context.GetClientNetwork(),
                    limits.PriceScreenClaim
                )
        );

        // Per tenant, the billing unit, spent by the roles the CanManageStore endpoints carrying it admit.
        options.AddPolicy(
            RateLimitPolicies.AiGeneration,
            context => TenantBucket(context, limits.AiGeneration, SecurityExtensions.CanManageStoreRoles)
        );

        // Per tenant: the tenant's credentials, and the channel's error-rate block, are per tenant. Spent by the owner
        // only, whom the TenantAdmin endpoints carrying it admit.
        options.AddPolicy(
            RateLimitPolicies.IntegrationCredentials,
            context => TenantBucket(context, limits.IntegrationCredentials, SecurityExtensions.TenantAdminRoles)
        );

        // Per user: a platform admin has no tenant for TenantBucket to key on, and the caller is who to slow down.
        // Anyone else reaching the SuperAdmin endpoint spends only their own bucket before authorization refuses them.
        options.AddPolicy(
            RateLimitPolicies.PlatformCredentials,
            context =>
                TokenBucket(
                    context.User.GetUserId() is int userId ? $"user:{userId}" : context.GetClientNetwork(),
                    limits.PlatformCredentials
                )
        );

        // Path-aware: the policy rides the whole Identity group (MapIdentityApi is one builder), but only the two
        // email-sending paths are throttled. The rest pass a no-op limiter, so a shared office IP can't lock a user out
        // of account management through a password reset elsewhere.
        options.AddPolicy(
            RateLimitPolicies.SensitiveEmail,
            context =>
                IsEmailSendingIdentityPath(context.Request.Path.Value)
                    ? TokenBucket(context.GetClientNetwork(), limits.SensitiveEmail)
                    : RateLimitPartition.GetNoLimiter<string>("identity-unthrottled")
        );

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = WriteRejectionAsync;
    }

    /// <summary>
    /// Turns a rejection into a 429 that looks like every other error response — a localized ProblemDetails written
    /// through the shared <see cref="IProblemDetailsService"/>, with the <c>code</c> extension and traceId — plus the
    /// <c>Retry-After</c> header. Serves every limiter, the global one included; the middleware has already set the
    /// status code by the time this runs, and request logging records the rejection with the caller's address.
    /// </summary>
    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;

        // One refill interval: the longest the caller waits for the next permit. Rounded up, never down — truncating
        // would advertise 0 seconds on the global budget, whose interval is 200 ms.
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
            httpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(
                CultureInfo.InvariantCulture
            );

        var localizer = httpContext.RequestServices.GetRequiredService<ILocalizer>();
        var problemDetails = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

        await problemDetails.WriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails =
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too Many Requests",
                    Detail = localizer[
                        "RateLimit.TooManyRequests",
                        "Too many requests. Please wait a moment and try again."
                    ],
                    Extensions = { ["code"] = "RateLimit.TooManyRequests" },
                },
            }
        );
    }

    /// <summary>A token bucket for one partition that refills a single permit every <c>Window / PermitLimit</c>, with
    /// no queue. The partitioned limiter replenishes all buckets from one shared timer, adding the fraction of a permit
    /// that has accrued since the last tick, so even the 200 ms global interval refills at its true rate.</summary>
    private static RateLimitPartition<string> TokenBucket(string partitionKey, RateLimit limit) =>
        RateLimitPartition.GetTokenBucketLimiter(
            partitionKey,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = limit.PermitLimit,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = limit.Window / limit.PermitLimit,
                QueueLimit = 0,
            }
        );

    /// <summary>
    /// A budget the whole tenant shares, spent only by a caller in <paramref name="admittedRoles"/> — the roles the
    /// endpoint's authorization policy lets through.
    /// </summary>
    /// <remarks>
    /// The limiter runs before authorization (Microsoft's order: shed a flood before doing any work), so a bucket keyed by
    /// the tenant alone is one any member of the tenant can drain: a StoreStaff's call that authorization is about to refuse
    /// would still spend the owner's permits, and five of them would lock the owner out of connecting the store. Any other
    /// caller — another role, a platform admin, a stranger — is refused by authorization one step later and is counted by
    /// the global budget meanwhile, so it takes no permit here.
    /// </remarks>
    internal static RateLimitPartition<string> TenantBucket(
        HttpContext context,
        RateLimit limit,
        IReadOnlyList<string> admittedRoles
    ) =>
        context.User.GetTenantId() is int tenantId && admittedRoles.Any(context.User.IsInRole)
            ? TokenBucket($"tenant:{tenantId}", limit)
            : RateLimitPartition.GetNoLimiter("tenant-budget-not-admitted");

    /// <summary>
    /// The product scan's budget: a counter's own for a signed-in seller reading the tenant's pieces, the public one
    /// for everyone else.
    /// </summary>
    /// <remarks>
    /// The endpoint is anonymous for the public QR page, and the till reads every swept barcode through it too. A whole
    /// tenant sits behind one address, so counting its tills by network would pool them with every customer on its
    /// Wi-Fi into the thirty a minute meant for scraping. A signed-in own-tenant read is counted per user (the global
    /// limiter's key), so two sellers do not share a bucket, and a seller and a stranger on one network do not either.
    /// <para>
    /// A request that could resolve another tenant's code stays on the public per-network budget, signed in or not: the
    /// higher rate is for the tenant's own catalogue, never for enumerating a stranger's. The limiter runs before model
    /// binding, so the query value is read raw, and only an absent <c>codeType</c> (the endpoint's default,
    /// <see cref="ScanCodeType.OwnTenant"/>) or one value that parses to <see cref="ScanCodeType.OwnTenant"/> counts as
    /// own-tenant, parsed as the binder parses (case-sensitive, surrounding whitespace trimmed). Anything else — <c>AnyTenant</c>, a repeated or empty value, one that does not parse — takes the public
    /// budget; the endpoint refuses an unparsable value with a 400 anyway.
    /// </para>
    /// </remarks>
    internal static RateLimitPartition<string> ScanBucket(HttpContext context, RateLimitingOptions limits) =>
        context.User.GetUserId() is int userId && ReadsOwnTenantOnly(context.Request)
            ? TokenBucket($"user:{userId}", limits.StaffScan)
            : TokenBucket(context.GetClientNetwork(), limits.PublicScan);

    /// <summary>True when the request leaves <c>codeType</c> at its own-tenant default, or names exactly
    /// that.</summary>
    private static bool ReadsOwnTenantOnly(HttpRequest request) =>
        request.Query["codeType"] is var values
        && (
            values.Count == 0
            || (
                values.Count == 1
                && Enum.TryParse(values[0], ignoreCase: false, out ScanCodeType codeType)
                && codeType == ScanCodeType.OwnTenant
            )
        );

    /// <summary>True for the two email-sending Identity endpoints that the sensitive-email limiter throttles.</summary>
    private static bool IsEmailSendingIdentityPath(string? path) =>
        path is not null
        && (
            path.EndsWith("/forgotPassword", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/resendConfirmationEmail", StringComparison.OrdinalIgnoreCase)
        );
}
