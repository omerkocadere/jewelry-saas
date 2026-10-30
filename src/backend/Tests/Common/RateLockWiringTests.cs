using KuyumSmart.Application;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.GetById;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
// Aliased because from in here a bare `Products` is this project's own KuyumSmart.Tests.Products
// namespace, which is nearer than any imported type.
using ProductEndpoints = KuyumSmart.Api.Endpoints.Products;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The three hops a basket's rate lock makes between the request and the pin: the two product endpoints
/// hand the id to their query, and the behaviour that pins it is registered where the pin can land.
/// </summary>
/// <remarks>
/// <para><see cref="RateLockBehaviourTests"/> says what the behaviour does once it is called, and that
/// every request a basket is priced through can carry a lock. Neither says the id gets there. Each hop
/// here is one hand-written line; without any one of them everything compiles, every other test stays
/// green, and the till prices or seals live — which nobody sees until the market moves between two
/// lines of one basket.</para>
///
/// <para>The two endpoints are the ones that pass the id as an argument. The rest bind their whole
/// query from the request (<c>[AsParameters]</c>, or the command as the body), where there is no
/// argument to forget.</para>
/// </remarks>
public class RateLockWiringTests
{
    private static readonly Guid Lock = Guid.NewGuid();

    /// <summary>
    /// Keeps the request it was sent and answers "not found" — what the endpoint does with the answer
    /// is not the question here.
    /// </summary>
    private sealed class RecordingSender : ISender
    {
        public object? Sent { get; private set; }

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default
        )
        {
            Sent = request;
            return Task.FromResult((TResponse)(object)Result.Failure<ProductDto>(ProductErrors.ScanProductNotFound));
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

    [Fact]
    public async Task AScanThatNamesALock_HandsItToTheQuery()
    {
        var sender = new RecordingSender();

        await ProductEndpoints.ScanProduct(sender, "YZK-00007", ScanCodeType.OwnTenant, Lock);

        Assert.Equal(new ScanProductQuery("YZK-00007", ScanCodeType.OwnTenant, Lock), sender.Sent);
    }

    /// <summary>The product list and a label on a stranger's phone send none, and are priced live.</summary>
    [Fact]
    public async Task AScanThatNamesNoLock_AsksWithNone()
    {
        var sender = new RecordingSender();

        await ProductEndpoints.ScanProduct(sender, "YZK-00007");

        Assert.Equal(new ScanProductQuery("YZK-00007", ScanCodeType.OwnTenant, RateLockId: null), sender.Sent);
    }

    /// <summary>What the counter asks when a basket's rate is renewed: each piece again, on the new lock.</summary>
    [Fact]
    public async Task AProductReadThatNamesALock_HandsItToTheQuery()
    {
        var sender = new RecordingSender();

        await ProductEndpoints.GetProductById(sender, 7, Lock);

        Assert.Equal(new GetProductByIdQuery(7, Lock), sender.Sent);
    }

    /// <summary>The product screen sends none, and is priced live.</summary>
    [Fact]
    public async Task AProductReadThatNamesNoLock_AsksWithNone()
    {
        var sender = new RecordingSender();

        await ProductEndpoints.GetProductById(sender, 7);

        Assert.Equal(new GetProductByIdQuery(7, RateLockId: null), sender.Sent);
    }

    /// <summary>
    /// The pin lands after the two refusals that need no rates and before anything that sits nearer the
    /// handler: a malformed or tenant-less request touches no lock, and nothing times a request or
    /// answers it from the cache ahead of the pin.
    /// </summary>
    /// <remarks>
    /// <para><b>Read off the container, the way a send reads it.</b> MediatR builds a request's pipeline
    /// from <c>GetServices&lt;IPipelineBehavior&lt;TRequest, TResponse&gt;&gt;()</c>, the first one
    /// outermost, so the order resolved here is the order the behaviours run in. Asked for a scan — a
    /// request that carries a lock — on the registration <see cref="DependencyInjection.AddApplication"/>
    /// makes, with a double for each thing the behaviours are built from and nothing asked of any.</para>
    ///
    /// <para><c>AddApplication</c> also scans the Mapster registers into the global config, as the app
    /// does at startup. Nothing in this project maps through that config, so no other test can tell.</para>
    ///
    /// <para><b>A behaviour written for one request is in the list too.</b> The ones the application
    /// registers are open generics, compared here by their definition; one closed over a single request
    /// has no definition to ask for, and is named by its own type — so registering one fails this test
    /// with the order in its message when the order is wrong, and not at all when it is right.</para>
    /// </remarks>
    [Fact]
    public void ThePinRunsAfterTheTwoRefusals_AndBeforeTheTimerAndTheCache()
    {
        using var provider = new ServiceCollection()
            .AddApplication()
            .AddTransient<IPipelineBehavior<ScanProductQuery, Result<ProductDto>>, ForScansOnly>()
            .AddLogging()
            .AddSingleton<ICurrentUser>(new FakeCurrentUser())
            .AddSingleton<IDataScope>(TestDataScope.Of(DataScope.Tenant(1)))
            .AddSingleton<ILocalizer>(new FakeLocalizer())
            .AddSingleton<IExchangeRateService>(new StubExchangeRateService(gramRate: null))
            .AddSingleton<ICacheService>(new RecordingCache())
            .AddSingleton(TimeProvider.System)
            .BuildServiceProvider();
        using var scope = provider.CreateScope();

        var order = scope
            .ServiceProvider.GetServices<IPipelineBehavior<ScanProductQuery, Result<ProductDto>>>()
            .Select(behaviour => behaviour.GetType())
            .Select(type => type.IsGenericType ? type.GetGenericTypeDefinition() : type)
            .ToList();

        int PlaceOf(Type behaviour)
        {
            var place = order.IndexOf(behaviour);
            Assert.True(place >= 0, $"{behaviour.Name} is not in the pipeline: {Named(order)}");
            return place;
        }

        void RunsBefore(Type first, Type second) =>
            Assert.True(
                PlaceOf(first) < PlaceOf(second),
                $"{first.Name} must run before {second.Name}: {Named(order)}"
            );

        RunsBefore(typeof(ValidationBehaviour<,>), typeof(RateLockBehaviour<,>));
        RunsBefore(typeof(TenantValidationBehaviour<,>), typeof(RateLockBehaviour<,>));
        RunsBefore(typeof(RateLockBehaviour<,>), typeof(PerformanceBehaviour<,>));
        RunsBefore(typeof(RateLockBehaviour<,>), typeof(CachingBehaviour<,>));
    }

    private static string Named(IEnumerable<Type> behaviours) =>
        string.Join(" → ", behaviours.Select(type => type.Name));

    /// <summary>A behaviour closed over one request, the way one written for scans alone would be registered.</summary>
    private sealed class ForScansOnly : IPipelineBehavior<ScanProductQuery, Result<ProductDto>>
    {
        public Task<Result<ProductDto>> Handle(
            ScanProductQuery request,
            RequestHandlerDelegate<Result<ProductDto>> next,
            CancellationToken cancellationToken
        ) => next(cancellationToken);
    }
}
