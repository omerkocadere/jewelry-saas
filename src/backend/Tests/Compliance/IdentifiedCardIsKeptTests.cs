using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Counterparties.DeleteCounterparty;
using KuyumSmart.Application.Counterparties.UpdateCounterparty;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// A customer whose identity was taken stays: the identification records are kept for eight years and shown on request
/// (md. 46), and the customer's card is the only way into them — so the card cannot be deleted, and cannot be turned
/// into a supplier's (which has no such tab). A customer who was never identified is as free as before.
/// </summary>
/// <remarks>Each test has a tenant of its own and removes what it made — see <see cref="IdentificationGateTests"/>.</remarks>
[Collection(SqlServerCollection.Name)]
public class IdentifiedCardIsKeptTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly List<int> _tenants = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        foreach (var tenant in _tenants)
        {
            await db.IdentityVerifications.IgnoreQueryFilters().Where(v => v.TenantId == tenant).ExecuteDeleteAsync();
            await db.Counterparties.IgnoreQueryFilters().Where(c => c.TenantId == tenant).ExecuteDeleteAsync();
        }
    }

    private async Task<(int Tenant, int Identified, int Plain)> TenantWithTwoCustomersAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _tenants.Add(tenant);

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        var identified = new Counterparty
        {
            TenantId = tenant,
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            Role = CounterpartyRole.Customer,
            NationalId = "12345678950",
        };
        var plain = new Counterparty
        {
            TenantId = tenant,
            FullName = "Ayşe Yılmaz",
            Type = CounterpartyType.Individual,
            Role = CounterpartyRole.Customer,
        };
        db.Counterparties.AddRange(identified, plain);
        await db.SaveChangesAsync();

        db.IdentityVerifications.Add(
            IdentityVerification.Record(
                tenant,
                identified.Id,
                IdentitySnapshot.Of(identified, IdentificationMethod.HandwrittenForm),
                IdentificationMethod.HandwrittenForm,
                [0xFF, 0xD8, 0xFF, 1],
                "image/jpeg",
                PrivacyNotice.Version,
                1,
                "Ayşe Satıcı",
                Now
            )
        );
        await db.SaveChangesAsync();
        return (tenant, identified.Id, plain.Id);
    }

    private static UpdateCounterpartyCommand Edit(int id, string name, CounterpartyRole role) =>
        new(id, name, CounterpartyType.Individual, role, null, null, null, null, null, null, null, null, null);

    [RequiresDockerFact]
    public async Task ACustomerWhoseIdentityWasTaken_CannotBeDeleted_ButAnotherCan()
    {
        var (tenant, identified, plain) = await TenantWithTwoCustomersAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var refused = await new DeleteCounterpartyCommandHandler(db).Handle(
            new DeleteCounterpartyCommand(identified),
            CancellationToken.None
        );
        Assert.Equal(CounterpartyErrors.HasIdentification, refused.Error);

        var allowed = await new DeleteCounterpartyCommandHandler(db).Handle(
            new DeleteCounterpartyCommand(plain),
            CancellationToken.None
        );
        Assert.True(allowed.IsSuccess, allowed.IsFailure ? allowed.Error.Code : null);
    }

    [RequiresDockerFact]
    public async Task ACustomerWhoseIdentityWasTaken_StaysACustomer_ButCanStillBeEdited()
    {
        var (tenant, identified, plain) = await TenantWithTwoCustomersAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);
        UpdateCounterpartyCommandHandler Handler() =>
            new(db, user, FakeScreening.Passing(), NullLogger<UpdateCounterpartyCommandHandler>.Instance);

        var refused = await Handler()
            .Handle(Edit(identified, "Ahmet Örnek", CounterpartyRole.Wholesaler), CancellationToken.None);
        Assert.Equal(CounterpartyErrors.HasIdentification, refused.Error);

        // Same role, another name: an edit like any other.
        var renamed = await Handler()
            .Handle(Edit(identified, "Ahmet Örnek Jr.", CounterpartyRole.Customer), CancellationToken.None);
        Assert.True(renamed.IsSuccess, renamed.IsFailure ? renamed.Error.Code : null);

        // A customer who was never identified may still become a wholesaler: that is the owner's own choice.
        var moved = await Handler()
            .Handle(Edit(plain, "Ayşe Yılmaz", CounterpartyRole.Wholesaler), CancellationToken.None);
        Assert.True(moved.IsSuccess, moved.IsFailure ? moved.Error.Code : null);
    }
}
