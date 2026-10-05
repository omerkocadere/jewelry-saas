using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Api.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The scan endpoint is anonymous for the public QR page, and the till reads every swept barcode through it too. The
/// public budget is for a caller nobody knows; a signed-in one is counted per user, on a budget sized for a counter.
/// </summary>
public class ScanRateBudgetTests
{
    private const string Shop = "203.0.113.7";

    private static readonly RateLimitingOptions Limits = new();

    private static HttpContext Caller(int? userId, string? codeType = null, string address = Shop)
    {
        var identity = userId is { } id
            ? new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test")
            : new ClaimsIdentity();

        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identity),
            Connection = { RemoteIpAddress = IPAddress.Parse(address) },
        };
        if (codeType is not null)
            context.Request.QueryString = new QueryString($"?codeType={codeType}");

        return context;
    }

    /// <summary>The permits a fresh bucket of this partition holds: its budget's burst, whatever the partition's key.</summary>
    private static long Burst(System.Threading.RateLimiting.RateLimitPartition<string> partition)
    {
        using var limiter = partition.Factory(partition.PartitionKey);
        return limiter.GetStatistics()!.CurrentAvailablePermits;
    }

    [Fact]
    public void AnAnonymousCaller_IsCountedPerNetwork_OnThePublicBudget()
    {
        var partition = RateLimitingExtensions.ScanBucket(Caller(null), Limits);

        Assert.Equal(Shop, partition.PartitionKey);
        Assert.Equal(30, Burst(partition));
    }

    [Fact]
    public void ASignedInCaller_IsCountedPerUser_OnTheStaffBudget()
    {
        var partition = RateLimitingExtensions.ScanBucket(Caller(42), Limits);

        Assert.Equal("user:42", partition.PartitionKey);
        Assert.Equal(120, Burst(partition));
    }

    [Fact]
    public void TwoUsersOnOneNetwork_DoNotShareABucket() =>
        Assert.NotEqual(
            RateLimitingExtensions.ScanBucket(Caller(42), Limits).PartitionKey,
            RateLimitingExtensions.ScanBucket(Caller(43), Limits).PartitionKey
        );

    [Fact]
    public void ASignedInUserAndAStranger_OnOneNetwork_DoNotShareABucket() =>
        Assert.NotEqual(
            RateLimitingExtensions.ScanBucket(Caller(42), Limits).PartitionKey,
            RateLimitingExtensions.ScanBucket(Caller(null), Limits).PartitionKey
        );

    /// <summary>
    /// The staff budget is for a seller reading the shop's own pieces. A request that could resolve another tenant's
    /// code is the public page's reach and spends the public budget, signed in or not.
    /// </summary>
    [Theory]
    [InlineData("AnyTenant")]
    [InlineData("anytenant")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData("Bogus")]
    [InlineData("OwnTenant,AnyTenant")]
    public void ASignedInCaller_WhoMayReachAnotherTenant_SpendsThePublicBudget(string codeType)
    {
        var partition = RateLimitingExtensions.ScanBucket(Caller(42, codeType), Limits);

        Assert.Equal(Shop, partition.PartitionKey);
        Assert.Equal(30, Burst(partition));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("OwnTenant")]
    [InlineData("owntenant")]
    [InlineData("0")]
    public void ASignedInCaller_ReadingTheShopsOwnPieces_SpendsTheStaffBudget(string? codeType)
    {
        var partition = RateLimitingExtensions.ScanBucket(Caller(42, codeType), Limits);

        Assert.Equal("user:42", partition.PartitionKey);
        Assert.Equal(120, Burst(partition));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("OwnTenant")]
    [InlineData("AnyTenant")]
    public void AnAnonymousCaller_SpendsThePublicBudget_WhateverItAsksFor(string? codeType)
    {
        var partition = RateLimitingExtensions.ScanBucket(Caller(null, codeType), Limits);

        Assert.Equal(Shop, partition.PartitionKey);
        Assert.Equal(30, Burst(partition));
    }

    [Fact]
    public void TheStaffBudget_FollowsItsOwnOption_NotThePublicOne()
    {
        var limits = new RateLimitingOptions
        {
            StaffScan = new() { PermitLimit = 7, Window = TimeSpan.FromMinutes(1) },
        };

        Assert.Equal(7, Burst(RateLimitingExtensions.ScanBucket(Caller(42), limits)));
        Assert.Equal(30, Burst(RateLimitingExtensions.ScanBucket(Caller(null), limits)));
    }

    [Fact]
    public void AStaffScanOfZero_FailsStartupValidation_AsItsNeighboursDo()
    {
        Assert.Equal(120, Validated("120").StaffScan.PermitLimit);
        Assert.Throws<OptionsValidationException>(() => Validated("0"));
    }

    /// <summary>Binds and validates the section the way <c>AddRateLimiting</c> does, so the attribute descent is the real one.</summary>
    private static RateLimitingOptions Validated(string staffScanPermits)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["RateLimiting:StaffScan:PermitLimit"] = staffScanPermits,
                    ["RateLimiting:StaffScan:Window"] = "00:01:00",
                }
            )
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services
            .AddOptions<RateLimitingOptions>()
            .BindConfiguration(RateLimitingOptions.SectionName)
            .ValidateDataAnnotations();
        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
    }

    [Fact]
    public void AppSettings_SaysTheSame_AsTheDefault()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var section = json.RootElement.GetProperty("RateLimiting");

        Assert.Equal(30, section.GetProperty("PublicScan").GetProperty("PermitLimit").GetInt32());
        Assert.Equal(120, section.GetProperty("StaffScan").GetProperty("PermitLimit").GetInt32());
        Assert.Equal(
            TimeSpan.FromMinutes(1),
            TimeSpan.Parse(
                section.GetProperty("StaffScan").GetProperty("Window").GetString()!,
                CultureInfo.InvariantCulture
            )
        );
    }
}
