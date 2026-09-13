using System.Net;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// Login, registration, the public scan and the password-reset mail are throttled per caller address. An IPv6
/// subscriber holds a whole /64, so a limiter keyed on the full address would hand a script a new budget per request;
/// the log, meanwhile, names the exact address the request came from.
/// </summary>
public class ClientAddressTests
{
    private static HttpContext From(string? address) =>
        new DefaultHttpContext { Connection = { RemoteIpAddress = address is null ? null : IPAddress.Parse(address) } };

    [Fact]
    public void An_IPv4_caller_is_counted_and_named_by_its_address()
    {
        var context = From("203.0.113.7");

        Assert.Equal("203.0.113.7", context.GetClientNetwork());
        Assert.Equal("203.0.113.7", context.GetClientIp());
    }

    [Fact]
    public void An_IPv4_caller_on_a_dual_stack_socket_is_still_an_IPv4_caller()
    {
        var context = From("::ffff:203.0.113.7");

        Assert.Equal("203.0.113.7", context.GetClientNetwork());
        Assert.Equal("203.0.113.7", context.GetClientIp());
    }

    [Fact]
    public void Rotating_addresses_inside_one_64_buys_no_new_budget()
    {
        var first = From("2001:db8:1:2::1");
        var rotated = From("2001:db8:1:2:ffff:ffff:ffff:fffe");

        Assert.Equal("2001:db8:1:2::/64", first.GetClientNetwork());
        Assert.Equal(first.GetClientNetwork(), rotated.GetClientNetwork());
        Assert.NotEqual(first.GetClientIp(), rotated.GetClientIp());
    }

    [Fact]
    public void Neighbouring_64s_are_different_callers()
    {
        Assert.NotEqual(From("2001:db8:1:2::1").GetClientNetwork(), From("2001:db8:1:3::1").GetClientNetwork());
    }

    [Fact]
    public void A_connection_without_an_address_shares_the_unknown_bucket_and_says_so()
    {
        var context = From(null);

        Assert.Equal(ClientAddressExtensions.Unknown, context.GetClientNetwork());
        Assert.Equal(ClientAddressExtensions.Unknown, context.GetClientIp());
    }
}
