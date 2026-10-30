using KuyumSmart.Application.AiStudio.Credits.Purchase;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The platform records a tenant's credit purchase, cash collected offline, from the platform scope: a request that
/// stands in no tenant and names the one it records for.
/// </summary>
/// <remarks>
/// Against a real server, because what is under test is the duplicate check against the filtered unique index on the
/// tenant's payments. Each purchase runs in a context of its own, as each request does; the handler commits in a
/// transaction of its own, so the rows stay.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CreditPurchaseTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 9, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The same bank reference twice for one tenant is a duplicate, said as a conflict rather than thrown by the unique
    /// index; the same reference in another tenant is that tenant's own and stops nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_reference_used_twice_is_refused_as_a_duplicate_from_platform()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var another = await TenantSeed.TenantAsync(fixture);
        var package = await PackageAsync();
        var reference = $"R{Guid.NewGuid():N}"[..20];

        var elsewhere = await PurchaseAsync(another, package, reference);
        var first = await PurchaseAsync(tenant, package, reference);
        var again = await PurchaseAsync(tenant, package, reference);

        Assert.True(elsewhere.IsSuccess, elsewhere.IsFailure ? elsewhere.Error.Code : null);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        Assert.Equal(CreditErrors.DuplicateTransactionReference.Code, again.Error.Code);
        Assert.Equal(ErrorType.Conflict, again.Error.Type);
    }

    private async Task<Result<int>> PurchaseAsync(int tenant, int package, string reference)
    {
        await using var platform = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        return await new CreateCreditPurchaseCommandHandler(platform, new FixedTimeProvider(Now)).Handle(
            new CreateCreditPurchaseCommand(tenant, package, TransactionReference: reference),
            CancellationToken.None
        );
    }

    private async Task<int> PackageAsync()
    {
        await using var db = fixture.CreateContext(DataScope.Platform);
        var package = CreditPackage.Create($"Paket {Guid.NewGuid():N}", credits: 10, validityDays: 30, price: 5m);
        db.CreditPackages.Add(package);
        await db.SaveChangesAsync();
        return package.Id;
    }
}
