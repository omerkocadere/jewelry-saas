using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Counterparties.Crm.SetCounterpartyTags;
using KuyumSmart.Application.Counterparties.DeleteCounterparty;
using KuyumSmart.Application.CounterpartyTags.DeleteCounterpartyTag;
using KuyumSmart.Application.CounterpartyTags.GetCounterpartyTags;
using KuyumSmart.Application.CounterpartyTags.UpdateCounterpartyTag;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// A label is carried by the cards the tenant can still open — and a card that was deleted carries
/// nothing, however many join rows it left behind.
/// </summary>
/// <remarks>
/// <para><b>What went wrong.</b> A deleted card keeps its <c>CounterpartyTagLinks</c>. The label list counted
/// those rows, and so did the guard on deleting a label: a tenant that removed the one card carrying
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
public class CounterpartyTagTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    private static readonly FakeCurrentUser Owner = new();

    private static readonly FakeCurrentUser Seller = new() { Role = AppRoles.StoreStaff, UserId = 7 };

    private sealed record Cards(int Counterparty, int Workshop, int Leaver, int Vip, int Regular, int Old);

    public Task InitializeAsync() => ClearAsync();

    public Task DisposeAsync() => ClearAsync();

    /// <remarks>
    /// This tenant's rows only, deleted ones included: <c>WithDeleted</c> lifts the soft-delete filter and
    /// leaves the tenant's. A neighbour on the shared container that leaves a card and its account in a
    /// tenant of its own would otherwise make this delete trip the account's restricting foreign key.
    /// </remarks>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.CounterpartyTagLinks.ExecuteDeleteAsync();
        await db.Counterparties.WithDeleted().ExecuteDeleteAsync();
        await db.CounterpartyTags.WithDeleted().ExecuteDeleteAsync();
    }

    private async Task<Cards> SeedAsync()
    {
        await using var db = fixture.CreateContext(Owner);

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var counterparty = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
        };
        var workshop = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ahmet Atölye",
            Type = CounterpartyType.Corporate,
            Role = CounterpartyRole.Workshop,
        };
        var leaver = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Ali Kaya",
            Type = CounterpartyType.Individual,
        };
        var vip = new CounterpartyTag
        {
            TenantId = Tenant,
            Name = "VIP",
            Color = "warn",
        };
        var regular = new CounterpartyTag
        {
            TenantId = Tenant,
            Name = "Düzenli",
            Color = "success",
        };
        var old = new CounterpartyTag
        {
            TenantId = Tenant,
            Name = "Eski",
            Color = "secondary",
        };

        db.Counterparties.AddRange(counterparty, workshop, leaver);
        db.CounterpartyTags.AddRange(vip, regular, old);
        await db.SaveChangesAsync();

        // Put on through the chip editor's own command, as a tenant does.
        foreach (var (card, tag) in new[] { (counterparty, vip), (workshop, regular), (leaver, old) })
        {
            var set = await new SetCounterpartyTagsCommandHandler(db, Owner).Handle(
                new SetCounterpartyTagsCommand(card.Id, [tag.Id]),
                CancellationToken.None
            );

            Assert.True(set.IsSuccess, set.IsFailure ? set.Error.Code : null);
        }

        return new Cards(counterparty.Id, workshop.Id, leaver.Id, vip.Id, regular.Id, old.Id);
    }

    private async Task<Dictionary<string, int>> CountsAsync(FakeCurrentUser asUser)
    {
        await using var db = fixture.CreateContext(asUser);

        var tags = await new GetCounterpartyTagsQueryHandler(db, asUser).Handle(
            new GetCounterpartyTagsQuery(),
            CancellationToken.None
        );

        return tags.Value.ToDictionary(t => t.Name, t => t.CounterpartyCount);
    }

    private async Task<Result> DeleteTagAsync(int id)
    {
        await using var db = fixture.CreateContext(Owner);

        return await new DeleteCounterpartyTagCommandHandler(db).Handle(
            new DeleteCounterpartyTagCommand(id),
            CancellationToken.None
        );
    }

    /// <summary>A label on a card that is there cannot be removed — and says how many carry it.</summary>
    [RequiresDockerFact]
    public async Task ALabel_OnALiveCard_IsCountedAndCannotBeDeleted()
    {
        var cards = await SeedAsync();

        Assert.Equal(
            new Dictionary<string, int>
            {
                ["VIP"] = 1,
                ["Düzenli"] = 1,
                ["Eski"] = 1,
            },
            await CountsAsync(Owner)
        );

        foreach (var (tag, name) in new[] { (cards.Vip, "VIP"), (cards.Regular, "Düzenli"), (cards.Old, "Eski") })
            AssertInUse((await DeleteTagAsync(tag)).Error, name, cardCount: 1);
    }

    /// <summary>
    /// The refusal says which label and how many cards hold it. It is an <see cref="Error"/> record
    /// whose arguments are an array, so two equal refusals are not <c>Equal</c>: the code and the
    /// arguments are compared instead.
    /// </summary>
    private static void AssertInUse(Error error, string name, int cardCount)
    {
        Assert.Equal("Counterparty.Tag.InUse", error.Code);
        Assert.Equal(new object[] { name, cardCount }, error.MessageArgs);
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
            var deleted = await new DeleteCounterpartyCommandHandler(db).Handle(
                new DeleteCounterpartyCommand(cards.Leaver),
                CancellationToken.None
            );

            Assert.True(deleted.IsSuccess, deleted.IsFailure ? deleted.Error.Code : null);
        }

        // The card is soft-deleted and its join row is still there: that is the state a tenant reached.
        await using (var db = fixture.CreateContext())
        {
            Assert.Equal(1, await db.CounterpartyTagLinks.CountAsync(l => l.CounterpartyTagId == cards.Old));
            Assert.True(
                await db.Counterparties.IgnoreQueryFilters().AnyAsync(c => c.Id == cards.Leaver && c.IsDeleted)
            );
        }

        Assert.Equal(0, (await CountsAsync(Owner))["Eski"]);
        Assert.True((await DeleteTagAsync(cards.Old)).IsSuccess);

        Assert.Equal(new Dictionary<string, int> { ["VIP"] = 1, ["Düzenli"] = 1 }, await CountsAsync(Owner));
        AssertInUse((await DeleteTagAsync(cards.Vip)).Error, "VIP", cardCount: 1);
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
        Assert.Equal(
            new Dictionary<string, int>
            {
                ["VIP"] = 1,
                ["Düzenli"] = 0,
                ["Eski"] = 1,
            },
            await CountsAsync(Seller)
        );
    }

    /// <summary>
    /// A rename that only changes the case is the tag itself, not a clash: the name column is compared
    /// case-insensitively, and the duplicate check leaves the tag being renamed out.
    /// </summary>
    /// <remarks>
    /// The case is Turkish, as PROD's collation has it: "Eski" in capitals is "ESKİ", and "VIP" in small letters is
    /// "vıp".
    /// </remarks>
    [RequiresDockerFact]
    public async Task ALabel_CanBeRenamedToItsOwnNameInAnotherCase()
    {
        var cards = await SeedAsync();

        await using (var db = fixture.CreateContext(Owner))
        {
            var renamed = await new UpdateCounterpartyTagCommandHandler(db).Handle(
                new UpdateCounterpartyTagCommand(cards.Old, "ESKİ", "secondary"),
                CancellationToken.None
            );

            Assert.True(renamed.IsSuccess, renamed.IsFailure ? renamed.Error.Code : null);

            var clash = await new UpdateCounterpartyTagCommandHandler(db).Handle(
                new UpdateCounterpartyTagCommand(cards.Old, "vıp", "secondary"),
                CancellationToken.None
            );

            Assert.Equal("Counterparty.Tag.NameAlreadyExists", clash.Error.Code);
        }

        Assert.Contains("ESKİ", (await CountsAsync(Owner)).Keys);
    }

    /// <summary>A card tagged a moment ago is counted at once: nothing is held back from the next read.</summary>
    [RequiresDockerFact]
    public async Task ACardTaggedJustNow_IsCountedAtOnce()
    {
        var cards = await SeedAsync();

        Assert.Equal(1, (await CountsAsync(Owner))["VIP"]);

        await using (var db = fixture.CreateContext(Owner))
        {
            var set = await new SetCounterpartyTagsCommandHandler(db, Owner).Handle(
                new SetCounterpartyTagsCommand(cards.Leaver, [cards.Vip, cards.Old]),
                CancellationToken.None
            );

            Assert.True(set.IsSuccess, set.IsFailure ? set.Error.Code : null);
        }

        Assert.Equal(2, (await CountsAsync(Owner))["VIP"]);
    }
}
