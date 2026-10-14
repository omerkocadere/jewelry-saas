using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Compliance.Reviews;
using KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatch;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Compliance;

public class DecideFreezeListMatchValidatorTests
{
    private static readonly DecideFreezeListMatchCommandValidator Validator = new(new FakeLocalizer());

    [Fact]
    public async Task SayingSomebodyElse_NeedsAReason()
    {
        var result = await Validator.TestValidateAsync(
            new DecideFreezeListMatchCommand(1, FreezeListMatchDecision.FalsePositive, "")
        );

        result.ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public async Task ConfirmingNeedsNoReason()
    {
        var result = await Validator.TestValidateAsync(
            new DecideFreezeListMatchCommand(1, FreezeListMatchDecision.Confirmed, null)
        );

        result.ShouldNotHaveAnyValidationErrors();
    }
}

[Collection(SqlServerCollection.Name)]
public class ReviewTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Monday = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static FakeCurrentUser OwnerOf(int shop) => new() { TenantId = shop, UserId = 11 };

    private static FreezeListEntry Entry(int number, FreezeListSection section = FreezeListSection.Domestic) =>
        new()
        {
            SourceNumber = number,
            Section = section,
            FullName = $"AHMET ÖRNEK {number}",
            IdentityText = "12345678901",
        };

    private async Task<int> CardAsync(int shop, string name = "Ahmet Örnek", decimal? openBalance = null)
    {
        await using var db = fixture.CreateContext(OwnerOf(shop));
        var card = new Counterparty
        {
            TenantId = shop,
            FullName = name,
            Type = CounterpartyType.Individual,
            NationalId = "12345678901",
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(card.Id);
        account.TenantId = shop;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();

        if (openBalance is { } amount)
        {
            var balance = CurrentAccountBalance.Open(account.Id, SettlementUnit.TRY);
            balance.TenantId = shop;
            var entry = CurrentAccountEntry.Create(
                account.Id,
                SettlementUnit.TRY,
                amount,
                CurrentAccountEntryType.Sale,
                new CurrentAccountEntryContext(Monday, ActorId: null, "Ayşe")
            );
            entry.TenantId = shop;
            db.CurrentAccountEntries.Add(entry);
            balance.Post(entry);
            db.CurrentAccountBalances.Add(balance);
            await db.SaveChangesAsync();
        }

        return card.Id;
    }

    /// <summary>A review written straight into the shop, created at <paramref name="created"/> — the fixture has no audit stamping.</summary>
    private async Task<int> MatchAsync(
        int shop,
        int cardId,
        int entryNumber,
        DateTimeOffset created,
        FreezeListMatchDecision? decided = null,
        FreezeListSection section = FreezeListSection.Domestic
    )
    {
        var match = FreezeListMatch.Open(
            shop,
            cardId,
            Entry(entryNumber, section),
            FreezeListMatchKind.Number,
            $"entry-{entryNumber}",
            $"card-{cardId}",
            created
        );
        match.Created = created;
        if (decided is { } decision)
            Assert.True(match.Decide(decision, "gerekçe", 11, "Ayşe Sahip", created).IsSuccess);

        await using var db = fixture.CreateContext(OwnerOf(shop));
        db.FreezeListMatches.Add(match);
        await db.SaveChangesAsync();
        return match.Id;
    }

    private async Task<PaginatedList<FreezeListMatchListItemDto>> ListAsync(
        FakeCurrentUser user,
        FreezeListMatchStatus? status = null
    )
    {
        await using var db = fixture.CreateContext(user);
        var listed = await new GetFreezeListMatchesQueryHandler(db).Handle(
            new GetFreezeListMatchesQuery { Status = status },
            CancellationToken.None
        );
        Assert.True(listed.IsSuccess, listed.IsFailure ? listed.Error.Code : null);
        return listed.Value;
    }

    private async Task<Result<FreezeListMatchDto>> OpenAsync(FakeCurrentUser user, int id)
    {
        await using var db = fixture.CreateContext(user);
        return await new GetFreezeListMatchQueryHandler(db).Handle(
            new GetFreezeListMatchQuery(id),
            CancellationToken.None
        );
    }

    private async Task<Result> DecideAsync(
        FakeCurrentUser user,
        int id,
        FreezeListMatchDecision decision,
        string? reason = null
    )
    {
        await using var db = fixture.CreateContext(user);
        return await new DecideFreezeListMatchCommandHandler(
            db,
            user,
            new FixedTimeProvider(Monday.AddHours(1))
        ).Handle(new DecideFreezeListMatchCommand(id, decision, reason), CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task TheList_ShowsOnlyThisShopsReviews_PendingFirst_ThenConfirmed_NewestFirst()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var other = await ShopSeed.ShopAsync(fixture);
        var card = await CardAsync(shop);
        var confirmed = await MatchAsync(shop, card, 1, Monday, FreezeListMatchDecision.Confirmed);
        var olderPending = await MatchAsync(shop, card, 2, Monday.AddHours(1));
        var newerPending = await MatchAsync(shop, card, 3, Monday.AddHours(2));
        var falsePositive = await MatchAsync(shop, card, 4, Monday.AddHours(3), FreezeListMatchDecision.FalsePositive);
        await MatchAsync(other, await CardAsync(other), 5, Monday.AddHours(4));

        var listed = await ListAsync(OwnerOf(shop));

        Assert.Equal([newerPending, olderPending, confirmed, falsePositive], listed.Items.Select(m => m.Id).ToArray());
        Assert.All(listed.Items, m => Assert.Equal("Ahmet Örnek", m.CounterpartyName));
    }

    [RequiresDockerFact]
    public async Task TheList_FiltersByStatus()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var card = await CardAsync(shop);
        await MatchAsync(shop, card, 1, Monday, FreezeListMatchDecision.Confirmed);
        var pending = await MatchAsync(shop, card, 2, Monday.AddHours(1));

        var listed = await ListAsync(OwnerOf(shop), FreezeListMatchStatus.Pending);

        Assert.Equal([pending], listed.Items.Select(m => m.Id).ToArray());
    }

    [RequiresDockerFact]
    public async Task OneReview_ShowsTheCardAndTheEntrySideBySide()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var card = await CardAsync(shop);
        var id = await MatchAsync(shop, card, 7, Monday, section: FreezeListSection.ForeignRequest);

        var opened = await OpenAsync(OwnerOf(shop), id);

        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
        Assert.Equal("Ahmet Örnek", opened.Value.Card.FullName);
        Assert.Equal("12345678901", opened.Value.Card.NationalId);
        Assert.Equal("AHMET ÖRNEK 7", opened.Value.Entry.FullName);
        Assert.Equal("12345678901", opened.Value.Entry.IdentityText);
        Assert.Equal(FreezeListSection.ForeignRequest, opened.Value.Entry.Section);
        Assert.Null(opened.Value.Decision);
        Assert.Null(opened.Value.Duties);
    }

    [RequiresDockerFact]
    public async Task AnotherShopsReview_IsNotFound()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var other = await ShopSeed.ShopAsync(fixture);
        var id = await MatchAsync(shop, await CardAsync(shop), 1, Monday);

        var opened = await OpenAsync(OwnerOf(other), id);
        var decided = await DecideAsync(OwnerOf(other), id, FreezeListMatchDecision.Confirmed);

        Assert.Equal(ComplianceErrors.MatchNotFound(id).Code, opened.Error.Code);
        Assert.Equal(ComplianceErrors.MatchNotFound(id).Code, decided.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ADecision_IsRecordedWithTheOwnersName_AndCannotBeChanged()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var owner = OwnerOf(shop);
        var id = await MatchAsync(shop, await CardAsync(shop), 1, Monday);

        var decided = await DecideAsync(owner, id, FreezeListMatchDecision.FalsePositive, "Doğum yılı farklı");
        var again = await DecideAsync(owner, id, FreezeListMatchDecision.Confirmed);

        Assert.True(decided.IsSuccess);
        Assert.Equal(ComplianceErrors.MatchAlreadyDecided, again.Error);
        var opened = (await OpenAsync(owner, id)).Value;
        Assert.Equal(FreezeListMatchStatus.FalsePositive, opened.Status);
        Assert.Equal(
            ("Test User", Monday.AddHours(1), "Doğum yılı farklı"),
            (opened.Decision!.DecidedByFullName, opened.Decision.DecidedAt, opened.Decision.Reason)
        );
    }

    [RequiresDockerFact]
    public async Task TwoOwnersDecidingAtOnce_TheLaterIsRefused_AndTheFirstDecisionStands()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var owner = OwnerOf(shop);
        var id = await MatchAsync(shop, await CardAsync(shop), 1, Monday);

        // The second owner's session read the review while it was still waiting.
        await using var late = fixture.CreateContext(owner);
        await late.FreezeListMatches.SingleAsync(m => m.Id == id);

        var first = await DecideAsync(owner, id, FreezeListMatchDecision.Confirmed);
        var second = await new DecideFreezeListMatchCommandHandler(
            late,
            owner,
            new FixedTimeProvider(Monday.AddHours(2))
        ).Handle(
            new DecideFreezeListMatchCommand(id, FreezeListMatchDecision.FalsePositive, "Başka biri"),
            CancellationToken.None
        );

        Assert.True(first.IsSuccess);
        Assert.Equal(ComplianceErrors.MatchAlreadyDecided, second.Error);
        Assert.Equal(FreezeListMatchStatus.Confirmed, (await OpenAsync(owner, id)).Value.Status);
    }

    [RequiresDockerFact]
    public async Task AConfirmedMatch_ListsTheDuties()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var card = await CardAsync(shop, openBalance: 500m);
        var id = await MatchAsync(shop, card, 1, Monday, FreezeListMatchDecision.Confirmed);

        var duties = (await OpenAsync(OwnerOf(shop), id)).Value.Duties;

        Assert.NotNull(duties);
        Assert.False(duties.ReportImmediately);
        Assert.Equal(new DateOnly(2026, 10, 26), duties.ReportBy);
        Assert.True(duties.ReportClaimsWithin30Days);
    }

    [RequiresDockerFact]
    public async Task AConfirmedUnSecurityCouncilMatch_IsReportedImmediately()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var card = await CardAsync(shop);
        var id = await MatchAsync(
            shop,
            card,
            1,
            Monday,
            FreezeListMatchDecision.Confirmed,
            FreezeListSection.UnSecurityCouncil
        );

        var duties = (await OpenAsync(OwnerOf(shop), id)).Value.Duties;

        Assert.NotNull(duties);
        Assert.True(duties.ReportImmediately);
        Assert.Null(duties.ReportBy);
        Assert.False(duties.ReportClaimsWithin30Days);
    }
}
