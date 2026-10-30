using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Finding one fiş, by the two things a jeweler has when they go looking for it.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the half that matters is a correlated subquery.</b> A fiş
/// holds a <c>CounterpartyId</c> and no name — the name is one table away — so searching by "Ahmet" is an
/// <c>EXISTS</c> over <c>Customers</c> composed into the page. That is also the half a screen cannot
/// be used to check: it needs a fiş written against a named customer. And it is the half worth
/// having, because nobody remembers a document number.</para>
///
/// <para>The other predicates in <c>SaleFilters</c> are exercised by every screen that reads through
/// it. What is pinned here is the search alone, and above all that a term matching nothing returns
/// nothing — the failure mode of a predicate that quietly does not apply is the whole list, and a
/// jeweler looking for a fiş that is not there reads the first row as the answer.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SaleSearchTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// <see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.
    /// </summary>
    /// <remarks>
    /// The fixture's context carries the app's tenant interceptor, which would stamp this same tenant on
    /// a row left at 0. Named here anyway, because the global filter is what these documents have to
    /// pass to come back at all, and a test that says which tenant it wrote under says which filter that
    /// is.
    /// </remarks>
    private const int Tenant = 1;

    /// <summary>A settled fiş: nothing on account, so one without a customer is legal.</summary>
    private static SaleDocument Fis(string documentNo, int storeId, int vaultId, int? counterpartyId)
    {
        var fis = SaleDocument.Complete(
            documentNo,
            storeId,
            vaultId,
            counterpartyId,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            [FisLines.Given(42_000m)],
            [FisLines.Taken(42_000m)],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, null, CurrentAccountFineValue: 0m),
            new SaleDocumentContext(Now, null, "Omer Kocadere"),
            IdentificationStamps.Small
        );

        fis.TenantId = Tenant;

        return fis;
    }

    /// <summary>Loads a clean tenant of three fişler and runs the filter over them.</summary>
    private async Task<List<string>> SearchAsync(string? term)
    {
        await using var db = fixture.CreateContext();

        // Each test owns the tables it reads: a document left behind by a neighbour would be a fiş
        // this tenant never wrote, and which documents come back is the entire question here.
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Counterparties.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        // Before the stores, and not because this class seeds any: a neighbour on the same container
        // does, and `Products` carries a real foreign key to `Stores`. Owning a table means owning
        // what hangs off it — left out, this passed alone and failed the moment anything else in the
        // collection put a product on a shelf.
        await db.Products.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        // The tenant outlives the tables above it, and has to exist at all: `Stores` carries a real
        // foreign key to it. Added once on a throwaway container, so identity hands it id 1 — which
        // is the id every row below is stamped with and the one the global filter reads.
        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Smoke Test Kasa", store.Id);
        vault.TenantId = Tenant;
        var ahmet = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ahmet Yılmaz",
            Type = CounterpartyType.Individual,
        };
        var mehmet = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
        };
        db.Vaults.Add(vault);
        db.Counterparties.AddRange(ahmet, mehmet);
        await db.SaveChangesAsync();

        db.SaleDocuments.AddRange(
            Fis("2026-00001", store.Id, vault.Id, ahmet.Id),
            Fis("2026-00002", store.Id, vault.Id, mehmet.Id),
            Fis("2026-00003", store.Id, vault.Id, counterpartyId: null)
        );
        await db.SaveChangesAsync();

        return await db
            .SaleDocuments.AsNoTracking()
            .ApplySaleFilters(new Term(term), db.Vaults.Select(v => v.Id), db.Counterparties)
            .OrderBy(d => d.DocumentNo)
            .Select(d => d.DocumentNo)
            .ToListAsync();
    }

    private static readonly string[] EveryFis = ["2026-00001", "2026-00002", "2026-00003"];

    [RequiresDockerFact]
    public async Task NoTerm_LeavesTheListAlone() => Assert.Equal(EveryFis, await SearchAsync(null));

    [RequiresDockerFact]
    public async Task ATermFindsAFisByItsCustomersName() => Assert.Equal(["2026-00001"], await SearchAsync("Ahmet"));

    [RequiresDockerFact]
    public async Task APartOfTheNameIsEnough_BecauseNobodyTypesTheWholeThing() =>
        Assert.Equal(["2026-00002"], await SearchAsync("Demir"));

    [RequiresDockerFact]
    public async Task ATermFindsAFisByPartOfItsNumber() => Assert.Equal(["2026-00003"], await SearchAsync("00003"));

    [RequiresDockerFact]
    public async Task ATermThatMatchesNothing_ReturnsNothing() => Assert.Empty(await SearchAsync("Hüseyin"));

    /// <summary>
    /// The name is compared in Turkish case, as PROD's collation compares it: "YILMAZ" is "Yılmaz" in capitals,
    /// and "yilmaz", with a dotted i, is another name.
    /// </summary>
    /// <remarks>
    /// A term lowered in C# before it reaches the database is a fiş the jeweler can no longer find:
    /// <c>ToLowerInvariant</c> makes "YILMAZ" "yilmaz".
    /// </remarks>
    [RequiresDockerFact]
    public async Task ACustomersNameIsFoundInTurkishCase()
    {
        Assert.Equal(["2026-00001"], await SearchAsync("YILMAZ"));
        Assert.Empty(await SearchAsync("yilmaz"));
    }

    [RequiresDockerFact]
    public async Task SurroundingSpaceIsTrimmedAway() =>
        // A phone keyboard adds one after an autocompleted word. Untrimmed it matches nothing, which
        // looks exactly like a fiş the tenant never wrote.
        Assert.Equal(["2026-00001"], await SearchAsync("  Ahmet "));

    [RequiresDockerFact]
    public async Task AWhitespaceTermIsNoTermAtAll() => Assert.Equal(EveryFis, await SearchAsync("   "));

    /// <summary>Only the search is set; every other predicate stands aside.</summary>
    private sealed record Term(string? SearchTerm) : ISaleFilter
    {
        public int? VaultId => null;
        public int? CounterpartyId => null;
        public SaleDocumentStatus? Status => null;
        public DateOnly? From => null;
        public DateOnly? To => null;
    }
}
