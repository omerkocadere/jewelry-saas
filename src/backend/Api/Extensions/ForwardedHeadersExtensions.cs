using KuyumSmart.Infrastructure.Configuration;
using Microsoft.AspNetCore.HttpOverrides;
// Microsoft.AspNetCore.HttpOverrides declares its own IPNetwork; alias the BCL types so the parses below read
// symmetrically instead of one of them carrying an inline full qualification.
using IPAddress = System.Net.IPAddress;
using IPNetwork = System.Net.IPNetwork;

namespace KuyumSmart.Api.Extensions;

public static class ForwardedHeadersExtensions
{
    /// <summary>Restores the real client IP and scheme from a reverse proxy — but only when one is configured.
    /// The allowlist and its validation live in <see cref="ProxyHeadersOptions"/> (bound and validated at startup
    /// like every other options type), so by the time this runs every entry is known to parse; see that type for
    /// why an empty allowlist deliberately disables the middleware rather than trusting everyone.</summary>
    public static WebApplication UseProxyHeaders(this WebApplication app)
    {
        var proxies = app.Configuration.GetSection(ProxyHeadersOptions.SectionName).Get<ProxyHeadersOptions>() ?? new();
        if (!proxies.IsConfigured)
            return app;

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            // Read right to left; one hop is the proxy's own entry. Raise only for a real chain.
            ForwardLimit = 1,
        };

        // Defaults trust IPv6 loopback; drop it so configuration is the entire allowlist.
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var proxy in proxies.KnownProxies)
            options.KnownProxies.Add(IPAddress.Parse(proxy));

        foreach (var network in proxies.KnownNetworks)
            options.KnownIPNetworks.Add(IPNetwork.Parse(network));

        app.UseForwardedHeaders(options);
        return app;
    }
}
