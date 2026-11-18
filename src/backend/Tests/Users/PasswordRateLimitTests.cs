using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Users;

/// <summary>
/// The two ways a signed-in caller sets a password are budgeted per caller, whatever network they come from: a wrong
/// guess at a current password counts towards no lockout, and an admin's resets each end another account's sessions.
/// The limiter is all that slows a session that is not its owner's.
/// </summary>
public class PasswordRateLimitTests
{
    /// <summary>The app's own limiter in front of one endpoint carrying a policy.</summary>
    private sealed class Limiter : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly RequestDelegate _app;

        public Limiter(string policy)
        {
            var services = new ServiceCollection().AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddRateLimiting();
            // The status is set by the middleware before it calls this; the app's own handler needs services the test
            // has no use for.
            services.PostConfigure<RateLimiterOptions>(options => options.OnRejected = (_, _) => ValueTask.CompletedTask);
            _provider = services.BuildServiceProvider();

            var endpoint = new Endpoint(null, new EndpointMetadataCollection(new EnableRateLimitingAttribute(policy)), policy);
            var pipeline = new ApplicationBuilder(_provider);
            pipeline.Use(next =>
                context =>
                {
                    context.SetEndpoint(endpoint);
                    return next(context);
                }
            );
            pipeline.UseRateLimiter();
            _app = pipeline.Build();
        }

        /// <summary>
        /// Whether a request from <paramref name="userId"/> at <paramref name="address"/> is refused —
        /// <paramref name="impersonatorId"/> acting as them, when one is named.
        /// </summary>
        /// <remarks>Admitted, the request runs off the end of this bare pipeline (404); refused, the limiter answers 429.</remarks>
        public async Task<bool> RefusesAsync(int userId, string address, int? impersonatorId = null)
        {
            List<Claim> claims = [new(ClaimTypes.NameIdentifier, userId.ToString(CultureInfo.InvariantCulture))];
            if (impersonatorId is { } impersonator)
                claims.Add(
                    new(
                        ClaimsPrincipalExtensions.ImpersonatorIdClaimType,
                        impersonator.ToString(CultureInfo.InvariantCulture)
                    )
                );

            var context = new DefaultHttpContext
            {
                RequestServices = _provider,
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")),
                Connection = { RemoteIpAddress = IPAddress.Parse(address) },
            };
            await _app(context);
            return context.Response.StatusCode == StatusCodes.Status429TooManyRequests;
        }

        public ValueTask DisposeAsync() => _provider.DisposeAsync();
    }

    /// <summary>
    /// Five changes in fifteen minutes, from five networks: the sixth is refused, wherever it comes from, and another
    /// account still changes its own.
    /// </summary>
    [Fact]
    public async Task A_sixth_password_change_in_the_window_is_refused_on_any_network()
    {
        await using var limiter = new Limiter(RateLimitPolicies.PasswordChange);

        for (var i = 1; i <= 5; i++)
            Assert.False(await limiter.RefusesAsync(1, $"198.51.100.{i}"), $"Change {i} was refused.");

        Assert.True(await limiter.RefusesAsync(1, "203.0.113.99"));
        Assert.False(await limiter.RefusesAsync(2, "203.0.113.99"));
    }

    /// <summary>Ten resets in ten minutes by one admin, from any network; the eleventh is refused, and another admin still resets.</summary>
    [Fact]
    public async Task An_admins_eleventh_reset_in_the_window_is_refused_on_any_network()
    {
        await using var limiter = new Limiter(RateLimitPolicies.PasswordReset);

        for (var i = 1; i <= 10; i++)
            Assert.False(await limiter.RefusesAsync(1, $"198.51.100.{i}"), $"Reset {i} was refused.");

        Assert.True(await limiter.RefusesAsync(1, "203.0.113.99"));
        Assert.False(await limiter.RefusesAsync(2, "203.0.113.99"));
    }

    /// <summary>
    /// A SuperAdmin acting as a user spends their own budget, not the user's: the attempts are theirs, and the user's own
    /// session keeps its five. Across users they impersonate, it is still one budget.
    /// </summary>
    [Fact]
    public async Task An_impersonated_attempt_spends_the_impersonators_budget_not_the_users()
    {
        await using var limiter = new Limiter(RateLimitPolicies.PasswordChange);
        const int superAdmin = 1, user = 3, anotherUser = 4;

        for (var i = 1; i <= 5; i++)
            Assert.False(await limiter.RefusesAsync(user, "198.51.100.1", impersonatorId: superAdmin), $"Attempt {i} was refused.");

        Assert.True(await limiter.RefusesAsync(user, "198.51.100.1", impersonatorId: superAdmin));
        Assert.False(await limiter.RefusesAsync(user, "203.0.113.5"), "The user's own session paid for the SuperAdmin's attempts.");
        Assert.True(await limiter.RefusesAsync(anotherUser, "198.51.100.1", impersonatorId: superAdmin));
    }

    /// <summary>The budgets the deployed app reads are the ones the defaults state, and the ones above.</summary>
    [Theory]
    [InlineData(nameof(RateLimitingOptions.PasswordChange), 5, "00:15:00")]
    [InlineData(nameof(RateLimitingOptions.PasswordReset), 10, "00:10:00")]
    public void AppSettings_says_what_the_defaults_say(string budgetName, int permits, string window)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
        var budget = json.RootElement.GetProperty("RateLimiting").GetProperty(budgetName);
        var defaults = (RateLimit)typeof(RateLimitingOptions).GetProperty(budgetName)!.GetValue(new RateLimitingOptions())!;

        Assert.Equal(permits, defaults.PermitLimit);
        Assert.Equal(TimeSpan.Parse(window, CultureInfo.InvariantCulture), defaults.Window);
        Assert.Equal(permits, budget.GetProperty("PermitLimit").GetInt32());
        Assert.Equal(defaults.Window, TimeSpan.Parse(budget.GetProperty("Window").GetString()!, CultureInfo.InvariantCulture));
    }
}
