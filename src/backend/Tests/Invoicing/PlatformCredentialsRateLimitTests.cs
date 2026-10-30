using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Api.Endpoints.Admin;
using KuyumSmart.Api.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Saving a tenant's PayFlex account logs in at PayFlex with the typed password, so a platform admin's saves are
/// budgeted per admin: ten in ten minutes, the eleventh refused, and one admin's retries never spend another's.
/// </summary>
public class PlatformCredentialsRateLimitTests
{
    private static DefaultHttpContext Admin(int userId) =>
        new()
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, userId.ToString(CultureInfo.InvariantCulture))],
                    "test"
                )
            ),
            Connection = { RemoteIpAddress = IPAddress.Parse("203.0.113.7") },
        };

    [Fact]
    public async Task AnAdminsEleventhSave_InTenMinutes_IsRefused_AndAnotherAdminStillSaves()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddRateLimiting();
        // The status is set by the middleware before it calls this; the app's own handler needs services the test has no use for.
        services.PostConfigure<RateLimiterOptions>(options => options.OnRejected = (_, _) => ValueTask.CompletedTask);
        await using var provider = services.BuildServiceProvider();

        var endpoint = new Endpoint(
            null,
            new EndpointMetadataCollection(new EnableRateLimitingAttribute(RateLimitPolicies.PlatformCredentials)),
            nameof(TenantInvoicing.SaveTenantPayFlexAccount)
        );
        var pipeline = new ApplicationBuilder(provider);
        pipeline.Use(next =>
            context =>
            {
                context.SetEndpoint(endpoint);
                return next(context);
            }
        );
        pipeline.UseRateLimiter();
        var app = pipeline.Build();

        // Admitted, the request runs off the end of this bare pipeline (404); refused, the limiter answers 429.
        async Task<bool> RefusedAsync(int userId)
        {
            var context = Admin(userId);
            context.RequestServices = provider;
            await app(context);
            return context.Response.StatusCode == StatusCodes.Status429TooManyRequests;
        }

        for (var i = 0; i < 10; i++)
            Assert.False(await RefusedAsync(1));

        Assert.True(await RefusedAsync(1));
        Assert.False(await RefusedAsync(2));
    }

    [Fact]
    public void AppSettings_SaysTheSame_AsTheDefault()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var budget = json.RootElement.GetProperty("RateLimiting").GetProperty("PlatformCredentials");
        var defaults = new RateLimitingOptions().PlatformCredentials;

        Assert.Equal(defaults.PermitLimit, budget.GetProperty("PermitLimit").GetInt32());
        Assert.Equal(
            defaults.Window,
            TimeSpan.Parse(budget.GetProperty("Window").GetString()!, CultureInfo.InvariantCulture)
        );
    }
}
