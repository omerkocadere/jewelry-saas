using KuyumSmart.Application.Counterparties.GetCounterparties;
using KuyumSmart.Application.Counterparties.SearchCounterparties;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// A customer is found by name as a user reads it, case and marks aside, in the customer list and in the counter's
/// picker alike: the two share one search (<c>WhereMatchesSearch</c>), the term folded as the card's key is
/// (<see cref="Counterparty.NameSearchKey"/>).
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
    /// "YILMAZ" is "Yılmaz" in Turkish capitals, so it finds Ahmet Yılmaz.
    /// </summary>
    /// <remarks>
    /// The term is folded in C# as the key was (<c>TextFolding.FoldDiacritics</c>): "YILMAZ" and "Yılmaz" are both
    /// "yilmaz", and the database compares the two byte for byte. A term sent unfolded matches no key.
    /// </remarks>
    [RequiresDockerFact]
    public async Task ANameIsFoundInTurkishCase()
    {
        Assert.Equal(["Ahmet Yılmaz"], await ListedAsync("YILMAZ"));
        Assert.Equal(["Ahmet Yılmaz"], await PickedAsync("YILMAZ"));
    }

    /// <summary>
    /// A Turkish name typed with or without its marks is one name: "yilmaz", "YILMAZ" and "Yılmaz" each find Ahmet
    /// Yılmaz, and "demır" finds Mehmet Demir.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData("yilmaz", "Ahmet Yılmaz")]
    [InlineData("YILMAZ", "Ahmet Yılmaz")]
    [InlineData("Yılmaz", "Ahmet Yılmaz")]
    [InlineData("ahmet yil", "Ahmet Yılmaz")]
    [InlineData("demır", "Mehmet Demir")]
    public async Task ANameIsFoundWithOrWithoutItsMarks(string term, string name)
    {
        Assert.Equal([name], await ListedAsync(term));
        Assert.Equal([name], await PickedAsync(term));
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
