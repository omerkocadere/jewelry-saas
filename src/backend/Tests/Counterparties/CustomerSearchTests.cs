using KuyumSmart.Application.Counterparties.GetCounterparties;
using KuyumSmart.Application.Counterparties.SearchCounterparties;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// A customer is found by name in Turkish case, as PROD's collation compares it, in the customer list and in the
/// counter's picker alike: the two share one search (<c>WhereMatchesSearch</c>).
/// </summary>
/// <remarks>
/// A tenant of its own with two customers, Ahmet Yılmaz and Mehmet Demir, removed when the test ends.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CustomerSearchTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private readonly FakeCurrentUser _owner = FakeCurrentUser.ATenant();

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext(_owner);
        db.Counterparties.AddRange(
            new Counterparty { FullName = "Ahmet Yılmaz", Type = CounterpartyType.Individual },
            new Counterparty { FullName = "Mehmet Demir", Type = CounterpartyType.Individual }
        );
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext(_owner);
        await db.Counterparties.IgnoreQueryFilters().Where(c => c.TenantId == _owner.TenantId).ExecuteDeleteAsync();
    }

    /// <summary>
    /// "YILMAZ" is "Yılmaz" in capitals, and "yilmaz", with a dotted i, is another name.
    /// </summary>
    /// <remarks>
    /// A term lowered in C# before it reaches the database is a customer the seller can no longer find:
    /// <c>ToLowerInvariant</c> makes "YILMAZ" "yilmaz".
    /// </remarks>
    [RequiresDockerFact]
    public async Task ANameIsFoundInTurkishCase()
    {
        Assert.Equal(["Ahmet Yılmaz"], await ListedAsync("YILMAZ"));
        Assert.Equal(["Ahmet Yılmaz"], await PickedAsync("YILMAZ"));

        Assert.Empty(await ListedAsync("yilmaz"));
        Assert.Empty(await PickedAsync("yilmaz"));
    }

    private async Task<List<string>> ListedAsync(string term)
    {
        await using var db = fixture.CreateContext(_owner);
        var page = await new GetCounterpartiesQueryHandler(db, _owner).Handle(
            new GetCounterpartiesQuery { SearchTerm = term, PageSize = 50 },
            CancellationToken.None
        );

        return [.. page.Value.Items.Select(c => c.FullName)];
    }

    private async Task<List<string>> PickedAsync(string term)
    {
        await using var db = fixture.CreateContext(_owner);
        var found = await new SearchCounterpartiesQueryHandler(db, _owner).Handle(
            new SearchCounterpartiesQuery(term),
            CancellationToken.None
        );

        return [.. found.Value.Select(c => c.FullName)];
    }
}
