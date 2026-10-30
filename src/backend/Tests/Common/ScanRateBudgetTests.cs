using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProductsEndpoint = KuyumSmart.Api.Endpoints.Products;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The scan endpoint is anonymous for the public QR page, and the till reads every swept barcode through it too. The
/// public budget is for a caller nobody knows; a signed-in one is counted per user, on a budget sized for a counter.
/// </summary>
public class ScanRateBudgetTests
{
    private const string Tenant = "203.0.113.7";

    private static readonly RateLimitingOptions Limits = new();

    private static HttpContext Caller(int? userId, string? codeType = null, string address = Tenant)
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

        Assert.Equal(Tenant, partition.PartitionKey);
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
    /// The staff budget is for a seller reading the tenant's own pieces. A request that could resolve another tenant's
    /// code is the public page's reach and spends the public budget, signed in or not.
    /// </summary>
    [Theory]
    [InlineData("AnyTenant")]
    [InlineData("anytenant")]
    [InlineData("owntenant")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData("Bogus")]
    [InlineData("OwnTenant,AnyTenant")]
    [InlineData("0&codeType=1")]
    [InlineData("1&codeType=0")]
    [InlineData("5")]
    public void ASignedInCaller_WhoMayReachAnotherTenant_SpendsThePublicBudget(string codeType)
    {
        var partition = RateLimitingExtensions.ScanBucket(Caller(42, codeType), Limits);

        Assert.Equal(Tenant, partition.PartitionKey);
        Assert.Equal(30, Burst(partition));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("OwnTenant")]
    [InlineData("0")]
    [InlineData("%20OwnTenant")]
    [InlineData("OwnTenant%20")]
    public void ASignedInCaller_ReadingTheTenantsOwnPieces_SpendsTheStaffBudget(string? codeType)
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

        Assert.Equal(Tenant, partition.PartitionKey);
        Assert.Equal(30, Burst(partition));
    }

    /// <summary>Every <c>codeType</c> query a caller can send, as the raw text after <c>codeType=</c> (null: not sent).</summary>
    public static TheoryData<string?> CodeTypeQueries =>
        [
            null,
            "OwnTenant",
            "owntenant",
            "0",
            "%20OwnTenant",
            "OwnTenant%20",
            "AnyTenant",
            "anytenant",
            "1",
            "5",
            "",
            "Bogus",
            "OwnTenant,AnyTenant",
            "0&codeType=1",
            "1&codeType=0",
        ];

    /// <summary>
    /// The limiter runs before binding, so the partition reads <c>codeType</c> by itself. It must read it as the
    /// endpoint's own binder does: whatever it sends to the staff budget has to bind to <c>OwnTenant</c>, never to
    /// <c>AnyTenant</c> or to a refusal. Binding runs through the endpoint's real handler, by the same
    /// <c>RequestDelegateFactory</c> the app builds its endpoints with.
    /// </summary>
    [Theory]
    [MemberData(nameof(CodeTypeQueries))]
    public async Task WhatThePartitionCountsAsOwnTenant_IsWhatTheEndpointBindsAsOwnTenant(string? codeType)
    {
        var context = Caller(42, codeType);
        var onStaffBudget = RateLimitingExtensions.ScanBucket(context, Limits).PartitionKey == "user:42";

        var bound = await BindCodeTypeAsync(codeType);

        Assert.True(
            !onStaffBudget || bound == ScanCodeType.OwnTenant,
            $"codeType={codeType}: counted on the staff budget, but the endpoint binds it as {bound?.ToString() ?? "a refusal"}"
        );
    }

    /// <summary>Runs the scan endpoint's parameter binding and returns the <c>codeType</c> its query was sent with, or null if it refused.</summary>
    private static async Task<ScanCodeType?> BindCodeTypeAsync(string? codeType)
    {
        var sender = new CapturingSender();
        var services = new ServiceCollection().AddLogging().AddSingleton<ISender>(sender).BuildServiceProvider();
        var handler = RequestDelegateFactory.Create(
            ProductsEndpoint.ScanProduct,
            new RequestDelegateFactoryOptions { ServiceProvider = services, RouteParameterNames = ["code"] }
        );

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.RouteValues["code"] = "ABC";
        context.Response.Body = new MemoryStream();
        if (codeType is not null)
            context.Request.QueryString = new QueryString($"?codeType={codeType}");

        await handler.RequestDelegate(context);

        return sender.Received?.CodeType;
    }

    private sealed class CapturingSender : ISender
    {
        public ScanProductQuery? Received { get; private set; }

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default
        )
        {
            Received = (ScanProductQuery)(object)request;
            return Task.FromResult((TResponse)(object)Result.Success(new ProductDto()));
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// The policy the endpoint names, <c>PublicScan</c>, is the one that branches. Runs the app's own rate-limiter
    /// registration and its middleware: a signed-in own-tenant caller sweeps past the public thirty a minute, and the
    /// same sweep asking for another tenant's catalogue is refused at the thirty-first, as an anonymous one is.
    /// </summary>
    [Theory]
    [InlineData(42, null, 40, 0)]
    [InlineData(42, "OwnTenant", 40, 0)]
    [InlineData(42, "AnyTenant", 40, 10)]
    [InlineData(null, null, 40, 10)]
    public async Task ThePublicScanPolicy_IsWiredToTheBranchingPartition(
        int? userId,
        string? codeType,
        int requests,
        int expectedRefused
    )
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddRateLimiting();
        // The status is set by the middleware before it calls this; the app's own handler needs services the test has no use for.
        services.PostConfigure<RateLimiterOptions>(options => options.OnRejected = (_, _) => ValueTask.CompletedTask);
        await using var provider = services.BuildServiceProvider();

        var endpoint = new Endpoint(
            null,
            new EndpointMetadataCollection(new EnableRateLimitingAttribute(RateLimitPolicies.PublicScan)),
            "scan"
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

        var refused = 0;
        for (var i = 0; i < requests; i++)
        {
            var context = Caller(userId, codeType);
            context.RequestServices = provider;
            await app(context);
            if (context.Response.StatusCode == StatusCodes.Status429TooManyRequests)
                refused++;
        }

        Assert.Equal(expectedRefused, refused);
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
