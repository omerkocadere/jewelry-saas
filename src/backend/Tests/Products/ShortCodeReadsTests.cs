using KuyumSmart.Application.Admin.ShortCodes;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Products.GetProductImage;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Services.ShortCode;
using KuyumSmart.Tests.TestSupport;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// A ShortCode names its shop. The two anonymous reads by one — a label scanned on a stranger's phone, a photo asked
/// for by the RFID handheld — read the piece in that shop's scope, through the tenant filter, and nothing else.
/// </summary>
/// <remarks>
/// The caller has no shop and no scope of its own; another shop holds a piece too, so a read that reached past the
/// shop the code names would have one to find.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class ShortCodeReadsTests(SqlServerFixture fixture) : IAsyncLifetime
{
    static ShortCodeReadsTests() => TypeAdapterConfig.GlobalSettings.Scan(typeof(ScanProductQuery).Assembly);

    private static readonly ShortCodeService ShortCodes = new(Options.Create(new ShortCodeOptions()));

    /// <summary>The shops this test stocked: their shelves are cleared after it, the container being shared.</summary>
    private readonly List<int> _stocked = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => ShopSeed.ClearShelvesAsync(fixture, [.. _stocked]);

    [RequiresDockerFact]
    public async Task Scan_by_short_code_reads_only_the_owning_shop()
    {
        var spy = new StatementSpy();
        await using var services = Services(spy);
        var (shop, piece) = await PublicPieceAsync(withPhoto: false);
        await PublicPieceAsync(withPhoto: false);

        spy.Clear();
        var result = await ScanAsync(services, ShortCodes.Encode(shop, piece));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal((piece, shop), (result.Value.Id, result.Value.TenantId));
        TenantReads.AssertEveryReadFilteredTo(fixture, shop, spy.Sent, ["Products"]);
        TenantReads.AssertNoShopWrittenByHand(spy.Sent);
    }

    [RequiresDockerFact]
    public async Task Product_image_reads_only_the_owning_shop()
    {
        var spy = new StatementSpy();
        await using var services = Services(spy);
        var (shop, piece) = await PublicPieceAsync();
        await PublicPieceAsync();

        spy.Clear();
        await using var request = services.CreateAsyncScope();
        var result = await ActivatorUtilities
            .CreateInstance<GetProductImageQueryHandler>(request.ServiceProvider)
            .Handle(new GetProductImageQuery(ShortCodes.Encode(shop, piece), "small"), CancellationToken.None);

        Assert.Equal($"signed:{PhotoOf(piece)}_small.webp", result.Value);
        TenantReads.AssertEveryReadFilteredTo(fixture, shop, spy.Sent, ["Products"]);
        TenantReads.AssertNoShopWrittenByHand(spy.Sent);
    }

    /// <summary>The handler as an anonymous request runs it: in a request scope of its own, set to no one's.</summary>
    private static async Task<Result<ProductDto>> ScanAsync(ServiceProvider services, string code)
    {
        await using var request = services.CreateAsyncScope();
        return await ActivatorUtilities
            .CreateInstance<ScanProductQueryHandler>(request.ServiceProvider)
            .Handle(new ScanProductQuery(code, ScanCodeType.AnyTenant), CancellationToken.None);
    }

    /// <summary>The fixture's database with the spy on every context, and nobody signed in.</summary>
    private ServiceProvider Services(StatementSpy spy) =>
        FixtureServices.Create(
            fixture,
            services =>
            {
                services.AddSingleton<IInterceptor>(spy);
                services.AddSingleton<IShortCodeService>(ShortCodes);
                services.AddSingleton<IExchangeRateService>(
                    new StubExchangeRateService(
                        gramRate: 3_000m,
                        pairs: new Dictionary<CurrencyCode, (decimal, decimal)>()
                    )
                );
                services.AddSingleton<ICloudFrontSigningService>(new PrefixUrlSigner());
                services.AddSingleton<ICurrentUser>(FakeCurrentUser.Anonymous());
                services.AddSingleton<ILocalizer>(new FakeLocalizer());
            }
        );

    /// <summary>A shop of its own that shows its pieces to the public, and one public piece of it.</summary>
    private async Task<(int Shop, int Piece)> PublicPieceAsync(bool withPhoto = true)
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        _stocked.Add(shop);
        var piece = (await ShopSeed.ProductsAsync(fixture, shop, 1))[0];
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        db.TenantSettings.Add(new TenantSettings { AllowPublicProducts = true });
        var product = await db.Products.SingleAsync(p => p.Id == piece);
        product.State = ProductState.Active;
        product.IsPublic = true;
        if (withPhoto)
            db.ProductImages.Add(new ProductImage { ProductId = piece, ImageKey = PhotoOf(piece) });
        await db.SaveChangesAsync();
        return (shop, piece);
    }

    private static string PhotoOf(int piece) => $"product-images/{piece}";
}
