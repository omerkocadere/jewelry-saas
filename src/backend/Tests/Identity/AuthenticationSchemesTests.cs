using System.Security.Claims;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Identity;

/// <summary>
/// The schemes <c>AddIdentityServices</c> leaves the app with. <c>AddIdentityApiEndpoints</c> stays for its default
/// scheme, whose challenge answers an anonymous API call with a 401 rather than a redirect to a login page; but its
/// default sign-in forwards to the bearer, so a sign-in that names no scheme would hand out a bearer token — one that
/// outlives a password change. Sign-in and sign-out default to the cookie instead.
/// </summary>
/// <remarks>The app's own registration over the real handlers; the host is never started.</remarks>
public class AuthenticationSchemesTests
{
    private static WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Services.AddIdentityServices(builder.Environment);
        return builder.Build();
    }

    private static DefaultHttpContext Request(IServiceScope scope)
    {
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("app.kuyumsmart.com.tr");
        http.Request.Path = "/api/Users/profile";
        http.Response.Body = new MemoryStream();
        return http;
    }

    [Fact]
    public async Task Sign_in_and_sign_out_default_to_the_cookie()
    {
        await using var app = Build();
        var schemes = app.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        Assert.Equal(IdentityConstants.ApplicationScheme, (await schemes.GetDefaultSignInSchemeAsync())?.Name);
        Assert.Equal(IdentityConstants.ApplicationScheme, (await schemes.GetDefaultSignOutSchemeAsync())?.Name);
    }

    /// <summary>A sign-in that names no scheme writes the session cookie and hands out no token.</summary>
    [Fact]
    public async Task A_sign_in_naming_no_scheme_writes_the_cookie_and_no_bearer_token()
    {
        await using var app = Build();
        using var scope = app.Services.CreateScope();
        var http = Request(scope);

        await http.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "test")));

        Assert.Contains(".KuyumSmart.Auth=", http.Response.Headers.SetCookie.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, http.Response.Body.Length);
    }

    /// <summary>The challenge is still the composite's: a 401 the SPA reads as a session that ended, never a redirect.</summary>
    [Fact]
    public async Task An_anonymous_call_is_answered_401_not_redirected()
    {
        await using var app = Build();
        using var scope = app.Services.CreateScope();
        var http = Request(scope);

        await http.ChallengeAsync();

        Assert.Equal(StatusCodes.Status401Unauthorized, http.Response.StatusCode);
        Assert.False(http.Response.Headers.ContainsKey("Location"));
        Assert.Equal("Bearer", http.Response.Headers.WWWAuthenticate.ToString());
    }
}
