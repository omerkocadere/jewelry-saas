using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Who is calling, when no one is signed in: the connection's remote address, as <c>UseProxyHeaders</c> left it. The
/// per-IP rate limiters and the request log both read it here, so they never disagree about who called.
/// </summary>
public static class ClientAddressExtensions
{
    /// <summary>A connection with no remote address (a test host, a socket host). Every such caller shares one bucket,
    /// and the log says so instead of saying nothing.</summary>
    public const string Unknown = "unknown";

    // C# 14 extension block, as in ClaimsPrincipalExtensions
    extension(HttpContext context) // NOSONAR — S1144 false positive: compiler generates a private type for the extension receiver; SonarQube does not yet support C# 14 extension block syntax
    {
        /// <summary>The caller's address. An IPv4 client reaching a dual-stack socket arrives IPv4-mapped
        /// (<c>::ffff:203.0.113.7</c>) and is written as the IPv4 address it is.</summary>
        public string GetClientIp() => Normalize(context.Connection.RemoteIpAddress)?.ToString() ?? Unknown;

        /// <summary>
        /// What a per-IP limiter counts by: an IPv4 address itself, an IPv6 address by its /64. A single subscriber is
        /// handed at least a /64 — 2^64 addresses — so keying on the full IPv6 address would give a caller a fresh
        /// budget on every request.
        /// </summary>
        public string GetClientNetwork() =>
            Normalize(context.Connection.RemoteIpAddress) switch
            {
                null => Unknown,
                { AddressFamily: AddressFamily.InterNetworkV6 } v6 => $"{Slash64(v6)}/64",
                var v4 => v4.ToString(),
            };
    }

    private static IPAddress? Normalize(IPAddress? address) =>
        address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address;

    private static IPAddress Slash64(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes);
    }
}
