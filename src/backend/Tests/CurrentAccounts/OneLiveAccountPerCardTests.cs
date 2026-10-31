using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// A card has one live account. The table holds that rule with a unique index filtered to live rows: a card whose
/// account was deleted may open another, and a card with a live one may not.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OneLiveAccountPerCardTests(SqlServerFixture fixture)
{
    private async Task<(FakeCurrentUser Tenant, int Card)> CardWithAnAccountAsync()
    {
        var tenant = FakeCurrentUser.OnTenant(await TenantSeed.TenantAsync(fixture));
        await using var db = fixture.CreateContext(tenant);
        var card = new Counterparty
        {
            FullName = "Ayşe Yılmaz",
            Type = CounterpartyType.Individual,
            Role = CounterpartyRole.Customer,
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();
        db.CurrentAccounts.Add(CurrentAccount.Open(card.Id));
        await db.SaveChangesAsync();
        return (tenant, card.Id);
    }

    [RequiresDockerFact]
    public async Task A_card_whose_account_was_deleted_opens_a_new_one()
    {
        var (tenant, card) = await CardWithAnAccountAsync();
        await using (var db = fixture.CreateContext(tenant))
        {
            db.CurrentAccounts.Remove(await db.CurrentAccounts.SingleAsync(a => a.CounterpartyId == card));
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            db.CurrentAccounts.Add(CurrentAccount.Open(card));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(tenant);
        Assert.Equal(
            [true, false],
            await read
                .CurrentAccounts.WithDeleted()
                .Where(a => a.CounterpartyId == card)
                .OrderBy(a => a.Id)
                .Select(a => a.IsDeleted)
                .ToListAsync()
        );
    }

    [RequiresDockerFact]
    public async Task A_card_with_a_live_account_cannot_open_another()
    {
        var (tenant, card) = await CardWithAnAccountAsync();
        await using var db = fixture.CreateContext(tenant);
        db.CurrentAccounts.Add(CurrentAccount.Open(card));

        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        Assert.Equal(2601, Assert.IsType<SqlException>(refused.InnerException).Number);
    }
}
