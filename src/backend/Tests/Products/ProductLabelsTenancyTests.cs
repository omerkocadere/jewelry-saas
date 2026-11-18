using KuyumSmart.Application.Admin.ShortCodes;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Products.GenerateProductLabelsPdf;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Infrastructure.Services.ShortCode;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// Labels print a tenant's own pieces only, and the tenant filter alone is what keeps them its own: a piece of another
/// tenant's is not found, and no statement names the tenant by hand.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ProductLabelsTenancyTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>The tenants this test stocked: their shelves are cleared after it, the container being
    /// shared.</summary>
    private readonly List<int> _stocked = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => TenantSeed.ClearShelvesAsync(fixture, [.. _stocked]);

    [RequiresDockerFact]
    public async Task Labels_print_the_tenants_own_pieces_through_the_filter_alone()
    {
        var spy = new StatementSpy();
        var printer = new RecordingPrinter();
        await using var services = Services(spy, printer);
        var (tenant, ours) = await PieceAsync();
        var (_, theirs) = await PieceAsync();

        spy.Clear();
        var printed = await LabelsAsync(services, tenant, ours);

        Assert.True(printed.IsSuccess, printed.IsFailure ? printed.Error.Code : null);
        Assert.Equal([ours], printer.Printed);
        TenantReads.AssertEveryReadFilteredTo(fixture, tenant, spy.Sent, ["Products"]);
        TenantReads.AssertNoTenantWrittenByHand(spy.Sent);

        var refused = await LabelsAsync(services, tenant, ours, theirs);

        Assert.Equal(ProductErrors.NotFound(theirs).Code, refused.Error.Code);
        Assert.Equal([ours], printer.Printed);
    }

    /// <summary>The command as a tenant admin's request runs it, in a request scope of its tenant.</summary>
    private static async Task<Result<byte[]>> LabelsAsync(ServiceProvider services, int tenant, params int[] pieces)
    {
        await using var request = services.CreateAsyncScope();
        request.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Tenant(tenant));
        return await ActivatorUtilities
            .CreateInstance<GenerateProductLabelsPdfCommandHandler>(
                request.ServiceProvider,
                FakeCurrentUser.OnTenant(tenant)
            )
            .Handle(new GenerateProductLabelsPdfCommand(pieces), CancellationToken.None);
    }

    /// <summary>The fixture's database with the spy on every context.</summary>
    private ServiceProvider Services(StatementSpy spy, RecordingPrinter printer) =>
        FixtureServices.Create(
            fixture,
            services =>
            {
                services.AddSingleton<IInterceptor>(spy);
                services.AddSingleton<IShortCodeService>(new ShortCodeService(Options.Create(new ShortCodeOptions())));
                services.AddSingleton<ILabelGenerationService>(printer);
            }
        );

    /// <summary>A tenant of its own, and one piece of it.</summary>
    private async Task<(int Tenant, int Piece)> PieceAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _stocked.Add(tenant);
        return (tenant, (await TenantSeed.ProductsAsync(fixture, tenant, 1))[0]);
    }

    /// <summary>Prints nothing; keeps the ids of the last pieces it was handed.</summary>
    private sealed class RecordingPrinter : ILabelGenerationService
    {
        public int[] Printed { get; private set; } = [];

        public Task<Result<byte[]>> GenerateLabelsAsync(
            Product[] products,
            string[] shortCodes,
            LabelType labelType = LabelType.Flag,
            LabelSheetSize? sheetSize = null,
            CancellationToken cancellationToken = default
        )
        {
            Printed = [.. products.Select(p => p.Id)];
            return Task.FromResult(Result.Success<byte[]>([1]));
        }
    }
}
