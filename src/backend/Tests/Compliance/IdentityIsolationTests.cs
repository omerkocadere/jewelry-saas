using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// Whose identification is whose: another shop's verification cannot be used, spent or read, and a supplier's card — which a
/// seller may not see — has no identity a seller can read either.
/// </summary>
/// <remarks>Every test has shops of its own and removes what it seeded, as the gate tests do.</remarks>
[Collection(SqlServerCollection.Name)]
public class IdentityIsolationTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly List<int> _shops = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        foreach (var shop in _shops)
        {
            await db.IdentityVerifications.IgnoreQueryFilters().Where(v => v.TenantId == shop).ExecuteDeleteAsync();
            await db.CurrentAccounts.IgnoreQueryFilters().Where(a => a.TenantId == shop).ExecuteDeleteAsync();
            await db.Counterparties.IgnoreQueryFilters().Where(c => c.TenantId == shop).ExecuteDeleteAsync();
        }
    }

    private async Task<(int Shop, int Card)> ShopWithACardAsync(CounterpartyRole role = CounterpartyRole.Customer)
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        _shops.Add(shop);

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shop));
        var card = new Counterparty
        {
            TenantId = shop,
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            Role = role,
            NationalId = "12345678950",
            Address = "Kapalıçarşı 1",
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(card.Id);
        account.TenantId = shop;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();
        return (shop, card.Id);
    }

    private async Task<int> VerificationAsync(int shop, int card)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shop));
        var verification = IdentityVerification.Record(
            shop,
            card,
            "{}",
            IdentificationMethod.HandwrittenForm,
            [0xFF, 0xD8, 0xFF],
            "image/jpeg",
            "2026-10-12",
            1,
            "Ayşe",
            Now.AddMinutes(-1)
        );
        db.IdentityVerifications.Add(verification);
        await db.SaveChangesAsync();
        return verification.Id;
    }

    [RequiresDockerFact]
    public async Task AnotherShopsVerification_IsUnusable_AndCannotBeSpent()
    {
        var (shopA, cardA) = await ShopWithACardAsync();
        var (shopB, cardB) = await ShopWithACardAsync();
        var verificationOfA = await VerificationAsync(shopA, cardA);

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shopB));
        var gate = new IdentificationGate(db, new FixedTimeProvider(Now), Options.Create(new IdentificationOptions()));

        // The id is guessable: it is the next integer. Shop B names it on a threshold fiş of its own card.
        var refused = await gate.CheckAsync(
            new IdentificationRequest(
                shopB,
                cardB,
                IdentifiedSource.Fis,
                TransactionSide.Gave,
                400_000m,
                Now,
                verificationOfA,
                null
            ),
            CancellationToken.None
        );
        Assert.Equal("Identification.VerificationUnusable", refused.Error.Code);

        // And were a pass for it forged, spending it finds no row of shop B's to spend.
        var forged = new IdentificationPass(
            new IdentificationStamp(400_000m, TransactionSide.Gave, 370_000m, null, verificationOfA),
            new IdentificationDemand(370_000m, 400_000m, IdentificationReason.Amount, []),
            []
        );
        var spent = await gate.SpendAsync(forged, cardB, IdentifiedSource.Fis, 1, CancellationToken.None);
        Assert.Equal("Identification.VerificationUnusable", spent.Error.Code);

        await using var read = fixture.CreateContext(FakeCurrentUser.OnTenant(shopA));
        Assert.Null((await read.IdentityVerifications.SingleAsync(v => v.Id == verificationOfA)).SaleDocumentId);
    }

    [RequiresDockerFact]
    public async Task TheIdentityOfAnotherShopsCard_IsNotFound()
    {
        var (_, cardA) = await ShopWithACardAsync();
        var (shopB, _) = await ShopWithACardAsync();
        var asB = FakeCurrentUser.OnTenant(shopB);
        await using var db = fixture.CreateContext(asB);

        var read = await new GetCounterpartyIdentityQueryHandler(db, asB).Handle(
            new GetCounterpartyIdentityQuery(cardA),
            CancellationToken.None
        );

        Assert.True(read.IsFailure);
        Assert.Equal(CounterpartyErrors.NotFound(cardA).Code, read.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ASuppliersIdentity_IsNotASellersToRead_ButTheOwnersIs()
    {
        var (shop, supplier) = await ShopWithACardAsync(CounterpartyRole.Wholesaler);
        var seller = new FakeCurrentUser
        {
            TenantId = shop,
            Role = AppRoles.StoreStaff,
            UserId = 7,
        };
        var owner = FakeCurrentUser.OnTenant(shop);

        await using (var asSeller = fixture.CreateContext(seller))
        {
            var refused = await new GetCounterpartyIdentityQueryHandler(asSeller, seller).Handle(
                new GetCounterpartyIdentityQuery(supplier),
                CancellationToken.None
            );
            Assert.Equal(CounterpartyErrors.NotFound(supplier).Code, refused.Error.Code);
        }

        await using var asOwner = fixture.CreateContext(owner);
        var read = await new GetCounterpartyIdentityQueryHandler(asOwner, owner).Handle(
            new GetCounterpartyIdentityQuery(supplier),
            CancellationToken.None
        );
        Assert.True(read.IsSuccess, read.IsFailure ? read.Error.Code : null);
        Assert.Equal("12345678950", read.Value.NationalId);
    }
}
