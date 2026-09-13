using System.ComponentModel.DataAnnotations;
using System.Net;

namespace KuyumSmart.Infrastructure.Configuration;

/// <summary>
/// The reverse proxies whose <c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c> headers may be trusted. Bound from
/// the <c>"ForwardedHeaders"</c> section — the section keeps the ASP.NET-conventional name ops staff look for,
/// while the type is named after its consumer (<c>UseProxyHeaders</c>) so it never collides with ASP.NET Core's
/// own <c>ForwardedHeadersOptions</c>.
/// <para>
/// Both lists empty (the default) means NO proxy is trusted and the forwarded-headers middleware is skipped
/// entirely, leaving <c>RemoteIpAddress</c> as the socket peer. That default is deliberate: the header is
/// caller-supplied text, so trusting it from anyone lets a caller forge a new IP per request and reset the
/// IP-partitioned rate limiters in <c>RateLimitingExtensions</c>. Behind a real proxy, list its addresses here AND
/// block direct network access to the origin — the allowlist alone is not enough if Kestrel stays publicly
/// reachable.
/// </para>
/// </summary>
public sealed class ProxyHeadersOptions : IValidatableObject
{
    public const string SectionName = "ForwardedHeaders";

    /// <summary>Individual proxy IP addresses (IPv4 or IPv6), e.g. <c>10.0.1.5</c>.</summary>
    public string[] KnownProxies { get; init; } = [];

    /// <summary>Proxy address ranges in CIDR notation, e.g. <c>10.0.0.0/16</c> — the practical form for a load
    /// balancer whose instance IPs rotate.</summary>
    public string[] KnownNetworks { get; init; } = [];

    /// <summary>True when a proxy is configured at all; false means "skip the middleware".</summary>
    public bool IsConfigured => KnownProxies.Length > 0 || KnownNetworks.Length > 0;

    /// <summary>Fails startup on a malformed entry. Silently dropping one would be far worse than a crash: the
    /// proxy's own address would stop being recognised, so every request's real client IP would be discarded and
    /// the rate limiters would partition on the proxy instead — one shared bucket for the whole internet. Reports
    /// EVERY bad entry at once rather than only the first, which is the point of going through the options
    /// pipeline instead of throwing from an inline parse loop.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var proxy in KnownProxies.Where(p => !IPAddress.TryParse(p, out _)))
            yield return new ValidationResult(
                $"{SectionName}:{nameof(KnownProxies)} has an invalid IP address: '{proxy}'.",
                [nameof(KnownProxies)]
            );

        foreach (var network in KnownNetworks.Where(n => !IPNetwork.TryParse(n, out _)))
            yield return new ValidationResult(
                $"{SectionName}:{nameof(KnownNetworks)} has an invalid CIDR range: '{network}'.",
                [nameof(KnownNetworks)]
            );
    }
}
