using KuyumSmart.Application.Customers.Crm.SetCustomerTags;
using KuyumSmart.Application.Customers.DeleteCustomer;
using KuyumSmart.Application.CustomerTags.DeleteCustomerTag;
using KuyumSmart.Application.CustomerTags.GetCustomerTags;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Customers;

/// <summary>
/// A label is carried by the cards the shop can still open — and a card that was deleted carries
/// nothing, however many join rows it left behind.
/// </summary>
/// <remarks>
/// <para><b>What went wrong.</b> A deleted card keeps its <c>CustomerTagLinks</c>. The label list counted
/// those rows, and so did the guard on deleting a label: a shop that removed the one card carrying
/// "VIP" was told the label sat on "1 müşteri" and could not be removed, with no card left to take it
/// off. The count was also cached for half an hour, so a card tagged a minute ago was not counted.</para>
///
/// <para><b>Against a real server</b>: the count is a question asked through the cards, and which
/// cards are visible is a predicate SQL has to apply.</para>
///
/// <para>Three cards — Mehmet Demir (a customer) tagged VIP, Ahmet Atölye (a workshop) tagged Düzenli,
/// Ali Kaya (a customer) tagged Eski — and an owner and a seller to read them.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CustomerTagTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    private static readonly FakeCurrentUser Owner = new();

    private static readonly FakeCurrentUser Seller = new() { Role = AppRoles.StoreStaff, UserId = 7 };

    private sealed record Cards(int Customer, int Workshop, int Leaver, int Vip, int Regular, int Old);

    public Task InitializeAsync() => ClearAsync();

    public Task DisposeAsync() => ClearAsync();

    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.CustomerTagLinks.ExecuteDeleteAsync();
        await db.Customers.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.CustomerTags.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    private async Task<Cards> SeedAsync()
    {
        await using var db = fixture.CreateContext(Owner);

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var customer = new Customer { TenantId = Tenant, FullName = "Mehmet Demir", Type = CustomerType.Individual };
        var workshop = new Customer
        {
            TenantId = Tenant,
            FullName = "Ahmet Atölye",
            Type = CustomerType.Corporate,
            Role = CounterpartyRole.Workshop,
        };
        var leaver = new Customer { TenantId = Tenant, FullName = "Ali Kaya", Type = CustomerType.Individual };
        var vip = new CustomerTag { TenantId = Tenant, Name = "VIP", Color = "warn" };
        var regular = new CustomerTag { TenantId = Tenant, Name = "Düzenli", Color = "success" };
        var old = new CustomerTag { TenantId = Tenant, Name = "Eski", Color = "secondary" };

        db.Customers.AddRange(customer, workshop, leaver);
        db.CustomerTags.AddRange(vip, regular, old);
        await db.SaveChangesAsync();

        // Put on through the chip editor's own command, as a shop does.
        foreach (var (card, tag) in new[] { (customer, vip), (workshop, regular), (leaver, old) })
        {
            var set = await new SetCustomerTagsCommandHandler(db, Owner).Handle(
                new SetCustomerTagsCommand(card.Id, [tag.Id]),
                CancellationToken.None
            );

            Assert.True(set.IsSuccess, set.IsFailure ? set.Error.Code : null);
        }

        return new Cards(customer.Id, workshop.Id, leaver.Id, vip.Id, regular.Id, old.Id);
    }

    private async Task<Dictionary<string, int>> CountsAsync(FakeCurrentUser asUser)
    {
        await using var db = fixture.CreateContext(asUser);

        var tags = await new GetCustomerTagsQueryHandler(db, asUser).Handle(new GetCustomerTagsQuery(), CancellationToken.None);

        return tags.Value.ToDictionary(t => t.Name, t => t.CustomerCount);
    }

    private async Task<Result> DeleteTagAsync(int id)
    {
        await using var db = fixture.CreateContext(Owner);

        return await new DeleteCustomerTagCommandHandler(db).Handle(new DeleteCustomerTagCommand(id), CancellationToken.None);
    }

    /// <summary>A label on a card that is there cannot be removed — and says how many carry it.</summary>
    [RequiresDockerFact]
    public async Task ALabel_OnALiveCard_IsCountedAndCannotBeDeleted()
    {
        var cards = await SeedAsync();

        Assert.Equal(new Dictionary<string, int> { ["VIP"] = 1, ["Düzenli"] = 1, ["Eski"] = 1 }, await CountsAsync(Owner));

        foreach (var tag in new[] { cards.Vip, cards.Regular, cards.Old })
            Assert.Equal(CustomerErrors.TagInUse, (await DeleteTagAsync(tag)).Error);
    }

    /// <summary>
    /// The card that carried it is deleted, so the label is carried by nothing: it counts none and goes.
    /// The other two, still on cards, stay.
    /// </summary>
    [RequiresDockerFact]
    public async Task ALabel_OnlyADeletedCardCarried_CountsNoneAndCanBeDeleted()
    {
        var cards = await SeedAsync();

        await using (var db = fixture.CreateContext(Owner))
        {
            var deleted = await new DeleteCustomerCommandHandler(db).Handle(
                new DeleteCustomerCommand(cards.Leaver),
                CancellationToken.None
            );

            Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Code : null);
        }

        // The card is soft-deleted and its join row is still there: that is the state a shop reached.
        await using (var db = fixture.CreateContext())
        {
            Assert.Equal(1, await db.CustomerTagLinks.CountAsync(l => l.CustomerTagId == cards.Old));
            Assert.True(await db.Customers.IgnoreQueryFilters().AnyAsync(c => c.Id == cards.Leaver && c.IsDeleted));
        }

        Assert.Equal(0, (await CountsAsync(Owner))["Eski"]);
        Assert.True((await DeleteTagAsync(cards.Old)).IsSuccess);

        Assert.Equal(new Dictionary<string, int> { ["VIP"] = 1, ["Düzenli"] = 1 }, await CountsAsync(Owner));
        Assert.Equal(CustomerErrors.TagInUse, (await DeleteTagAsync(cards.Vip)).Error);
    }

    /// <summary>
    /// A seller is served customers alone, so the count they read leaves a supplier's card out — the
    /// number is not a way to learn that one exists. A tag only a supplier carries reads as unused to them.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCount_LeavesASuppliersCardOut_ForASeller()
    {
        await SeedAsync();

        Assert.Equal(1, (await CountsAsync(Owner))["Düzenli"]);
        Assert.Equal(new Dictionary<string, int> { ["VIP"] = 1, ["Düzenli"] = 0, ["Eski"] = 1 }, await CountsAsync(Seller));
    }

    /// <summary>A card tagged a moment ago is counted at once: nothing is held back from the next read.</summary>
    [RequiresDockerFact]
    public async Task ACardTaggedJustNow_IsCountedAtOnce()
    {
        var cards = await SeedAsync();

        Assert.Equal(1, (await CountsAsync(Owner))["VIP"]);

        await using (var db = fixture.CreateContext(Owner))
        {
            var set = await new SetCustomerTagsCommandHandler(db, Owner).Handle(
                new SetCustomerTagsCommand(cards.Leaver, [cards.Vip, cards.Old]),
                CancellationToken.None
            );

            Assert.True(set.IsSuccess, set.IsFailure ? set.Error.Code : null);
        }

        Assert.Equal(2, (await CountsAsync(Owner))["VIP"]);
    }
}
