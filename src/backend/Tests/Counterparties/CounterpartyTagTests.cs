using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Counterparties.Crm.SetCounterpartyTags;
using KuyumSmart.Application.Counterparties.DeleteCounterparty;
using KuyumSmart.Application.CounterpartyTags.CreateCounterpartyTag;
using KuyumSmart.Application.CounterpartyTags.DeleteCounterpartyTag;
using KuyumSmart.Application.CounterpartyTags.GetCounterpartyTags;
using KuyumSmart.Application.CounterpartyTags.UpdateCounterpartyTag;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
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
    private const int Tenant = FakeCurrentUser.DefaultTenant;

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
    /// A rename that only changes the case is the tag itself, not a clash: names are compared as a user reads
    /// them (<see cref="CounterpartyTag.NameKey"/>), and the duplicate check leaves the tag being renamed out.
    /// </summary>
    /// <remarks>
    /// The case is Turkish: "Eski" in capitals is "ESKİ", and "VIP" in small letters is "vıp".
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

    /// <summary>
    /// A name is compared as a user reads it, case and marks aside: "vip" is VIP, "ISIK" is ışık. A second one is
    /// refused with the duplicate's own error, and the first stays the only one.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData("VIP", "vip")]
    [InlineData("ışık", "ISIK")]
    [InlineData("Düzenli Müşteri", "DUZENLI MUSTERI")]
    public async Task ASecondTag_NamedAsAUserReadsTheFirst_IsRefused(string first, string second)
    {
        await using var db = fixture.CreateContext(Owner);
        var handler = new CreateCounterpartyTagCommandHandler(db);

        var created = await handler.Handle(new CreateCounterpartyTagCommand(first, null), CancellationToken.None);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);

        var clash = await handler.Handle(new CreateCounterpartyTagCommand(second, null), CancellationToken.None);

        Assert.Equal("Counterparty.Tag.NameAlreadyExists", clash.Error.Code);
        Assert.Equal(ErrorType.Conflict, clash.Error.Type);
        Assert.Equal([first], await db.CounterpartyTags.Select(t => t.Name).ToListAsync());
    }

    /// <summary>
    /// A rename to another tag's name as a user reads it is refused: "duzenli" is Düzenli. To its own name in other
    /// letters it is the tag itself, and goes through.
    /// </summary>
    [RequiresDockerFact]
    public async Task ARename_ToAnotherTagsNameAsAUserReadsIt_IsRefused()
    {
        var cards = await SeedAsync();

        await using var db = fixture.CreateContext(Owner);
        var handler = new UpdateCounterpartyTagCommandHandler(db);

        var clash = await handler.Handle(
            new UpdateCounterpartyTagCommand(cards.Old, "duzenli", "secondary"),
            CancellationToken.None
        );
        var itself = await handler.Handle(
            new UpdateCounterpartyTagCommand(cards.Regular, "DUZENLI", "success"),
            CancellationToken.None
        );

        Assert.Equal("Counterparty.Tag.NameAlreadyExists", clash.Error.Code);
        Assert.True(itself.IsSuccess, itself.IsFailure ? itself.Error.Code : null);
    }

    /// <summary>
    /// The refusal names the tag that is there, as the list shows it: typed "duzenli", it is "Düzenli" that clashes, and
    /// a rename to "vıp" clashes with "VIP". A name the jeweler typed is not on the list to be found.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheRefusal_NamesTheTagThatIsThere()
    {
        var cards = await SeedAsync();

        await using var db = fixture.CreateContext(Owner);
        var created = await new CreateCounterpartyTagCommandHandler(db).Handle(
            new CreateCounterpartyTagCommand("duzenli", null),
            CancellationToken.None
        );
        var renamed = await new UpdateCounterpartyTagCommandHandler(db).Handle(
            new UpdateCounterpartyTagCommand(cards.Old, "vıp", "secondary"),
            CancellationToken.None
        );

        Assert.Equal("Counterparty.Tag.NameAlreadyExists", created.Error.Code);
        Assert.Equal(new object[] { "Düzenli" }, created.Error.MessageArgs);
        Assert.Equal("Counterparty.Tag.NameAlreadyExists", renamed.Error.Code);
        Assert.Equal(new object[] { "VIP" }, renamed.Error.MessageArgs);
    }

    /// <summary>
    /// Two tabs past the handler's check, or any writer that skips it: the table refuses a second live "vip" beside
    /// "VIP".
    /// </summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesASecondLiveTagOfTheSameName()
    {
        await SeedAsync();

        await using var db = fixture.CreateContext(Owner);
        db.CounterpartyTags.Add(new CounterpartyTag { TenantId = Tenant, Name = "vip" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    /// <summary>A deleted tag frees its name: the rule holds among the live ones.</summary>
    [RequiresDockerFact]
    public async Task ADeletedTag_FreesItsName()
    {
        await using var db = fixture.CreateContext(Owner);
        var create = new CreateCounterpartyTagCommandHandler(db);

        var first = await create.Handle(new CreateCounterpartyTagCommand("Kampanya", null), CancellationToken.None);
        Assert.True((await DeleteTagAsync(first.Value)).IsSuccess);

        var again = await create.Handle(new CreateCounterpartyTagCommand("KAMPANYA", null), CancellationToken.None);

        Assert.True(again.IsSuccess, again.IsFailure ? again.Error.Code : null);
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
