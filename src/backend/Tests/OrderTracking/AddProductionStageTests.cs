using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Setup.AddProductionStage;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Whoever sets a stage on a piece may add one by its name: the add path takes a name and nothing else, answers the new
/// stage, and refuses a name the tenant already holds without touching the stage that holds it.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AddProductionStageTests(SqlServerFixture fixture)
{
    private async Task<Result<ProductionStageDto>> AddAsync(FakeCurrentUser user, string name)
    {
        await using var db = fixture.CreateContext(user);
        return await new AddProductionStageCommandHandler(db).Handle(
            new AddProductionStageCommand(name),
            CancellationToken.None
        );
    }

    private async Task<int> StageAsync(FakeCurrentUser user, string name, StageColor color, int sortOrder = 0)
    {
        await using var db = fixture.CreateContext(user);
        var stage = ProductionStage.Create(name, sortOrder, color);
        db.ProductionStages.Add(stage);
        await db.SaveChangesAsync();
        return stage.Id;
    }

    [RequiresDockerFact]
    public async Task TheQuickAdd_AddsAnOrangeStage_AndAnswersIt()
    {
        var user = FakeCurrentUser.ATenant();

        var result = await AddAsync(user, "  P19 ");

        // Fails if: the name is stored untrimmed or the answer is not the stored stage.
        Assert.True(result.IsSuccess);
        await using var read = fixture.CreateContext(user);
        var stored = await read.ProductionStages.SingleAsync();
        Assert.Equal("P19", stored.Name);
        Assert.Equal(StageColor.Orange, stored.Color);
        Assert.Equal(0, stored.SortOrder);
        Assert.Equal(new ProductionStageDto(stored.Id, "P19", 0, StageColor.Orange), result.Value);
    }

    [RequiresDockerFact]
    public async Task ATakenName_IsRefused_AndTheStageStaysAsItWas()
    {
        var user = FakeCurrentUser.ATenant();
        var existing = await StageAsync(user, "P18", StageColor.Teal, 7);

        var result = await AddAsync(user, "  p18 ");

        // Fails if: the add path updates or upserts the stage it collides with, or checks the name before trimming it.
        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.DuplicateName, result.Error);
        await using var read = fixture.CreateContext(user);
        var stage = await read.ProductionStages.SingleAsync();
        Assert.Equal(existing, stage.Id);
        Assert.Equal("P18", stage.Name);
        Assert.Equal(StageColor.Teal, stage.Color);
        Assert.Equal(7, stage.SortOrder);
    }

    [RequiresDockerFact]
    public async Task ANameAnotherTenantHolds_IsFree()
    {
        var tenantA = FakeCurrentUser.ATenant();
        var tenantB = FakeCurrentUser.ATenant();
        await StageAsync(tenantA, "P19", StageColor.Teal);

        var result = await AddAsync(tenantB, "P19");

        // Fails if: the name check leaves the tenant filter (IgnoreQueryFilters, raw SQL).
        Assert.True(result.IsSuccess);
        await using var readB = fixture.CreateContext(tenantB);
        Assert.Equal("P19", (await readB.ProductionStages.SingleAsync()).Name);
        await using var readA = fixture.CreateContext(tenantA);
        Assert.Equal(StageColor.Teal, (await readA.ProductionStages.SingleAsync()).Color);
    }

    [RequiresDockerFact]
    public async Task ARenameOntoATakenName_IsStillRefused()
    {
        var user = FakeCurrentUser.ATenant();
        await StageAsync(user, "P18", StageColor.Teal);
        var cila = await StageAsync(user, "Cila", StageColor.Orange);

        await using var db = fixture.CreateContext(user);
        var renamed = await new SaveProductionStageCommandHandler(db).Handle(
            new SaveProductionStageCommand(cila, "P18", 0, StageColor.Orange),
            CancellationToken.None
        );

        // Fails if: Save no longer refuses a rename onto a name another stage holds.
        Assert.True(renamed.IsFailure);
        Assert.Equal(OrderTrackingErrors.DuplicateName, renamed.Error);
    }

    [RequiresDockerFact]
    public async Task ASaveUnderItsOwnName_IsNoDuplicateOfItself()
    {
        var user = FakeCurrentUser.ATenant();
        var cila = await StageAsync(user, "Cila", StageColor.Orange);

        await using var db = fixture.CreateContext(user);
        var recoloured = await new SaveProductionStageCommandHandler(db).Handle(
            new SaveProductionStageCommand(cila, "Cila", 0, StageColor.Teal),
            CancellationToken.None
        );

        // Fails if: NameTakenAsync is asked without the stage's own id excepted (a recolour would be refused).
        Assert.True(recoloured.IsSuccess);
    }

    /// <summary>
    /// Plays the other tab, as <c>OtherTabClaimsFirst</c> does for invoices: adds a stage by this name in the instant
    /// between the command's look at the names and its save, so only the unique index can tell the two apart.
    /// </summary>
    private sealed class OtherTabAddsFirst(SqlServerFixture fixture, FakeCurrentUser user, string name)
        : SaveChangesInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!_done)
            {
                _done = true;
                await using var other = fixture.CreateContext(user);
                other.ProductionStages.Add(ProductionStage.Create(name, 5, StageColor.Teal));
                await other.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }

    /// <summary>A save that fails for a reason that is no taken name.</summary>
    private sealed class SaveFails : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => throw new DbUpdateException("The save failed, and no stage by this name stands.");
    }

    [RequiresDockerFact]
    public async Task TwoAddsOfTheSameNameAtOnce_AnswerTheSecondDuplicateName_AndKeepTheFirstsStage()
    {
        var user = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(user, new OtherTabAddsFirst(fixture, user, "P19")))
        {
            var result = await new AddProductionStageCommandHandler(db).Handle(
                new AddProductionStageCommand("P19"),
                CancellationToken.None
            );

            // Fails if: the add path lets the unique index's DbUpdateException out (a 500) instead of asking the
            // database again and answering DuplicateName.
            Assert.True(result.IsFailure);
            Assert.Equal(OrderTrackingErrors.DuplicateName, result.Error);
        }

        await using var read = fixture.CreateContext(user);
        var stage = await read.ProductionStages.SingleAsync();
        Assert.Equal("P19", stage.Name);
        Assert.Equal(StageColor.Teal, stage.Color);
    }

    [RequiresDockerFact]
    public async Task ASaveOfANewStage_RacingAnotherTabsAdd_AnswersDuplicateName()
    {
        var user = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(user, new OtherTabAddsFirst(fixture, user, "P19"));

        var result = await new SaveProductionStageCommandHandler(db).Handle(
            new SaveProductionStageCommand(null, "P19", 1, StageColor.Orange),
            CancellationToken.None
        );

        // Fails if: Save lets the unique index's DbUpdateException out instead of answering DuplicateName.
        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.DuplicateName, result.Error);
    }

    [RequiresDockerFact]
    public async Task ARename_RacingAnotherTabsAdd_AnswersDuplicateName_AndTheStageKeepsItsName()
    {
        var user = FakeCurrentUser.ATenant();
        var cila = await StageAsync(user, "Cila", StageColor.Orange);
        await using (var db = fixture.CreateContext(user, new OtherTabAddsFirst(fixture, user, "P19")))
        {
            var result = await new SaveProductionStageCommandHandler(db).Handle(
                new SaveProductionStageCommand(cila, "P19", 0, StageColor.Orange),
                CancellationToken.None
            );

            // Fails if: Save lets the unique index's DbUpdateException out on a rename (the UPDATE collides, not an
            // INSERT).
            Assert.True(result.IsFailure);
            Assert.Equal(OrderTrackingErrors.DuplicateName, result.Error);
        }

        await using var read = fixture.CreateContext(user);
        Assert.Equal("Cila", (await read.ProductionStages.SingleAsync(s => s.Id == cila)).Name);
    }

    [RequiresDockerFact]
    public async Task ASaveThatFailsForAnotherReason_IsThrown_NotAnsweredAsADuplicate()
    {
        var user = FakeCurrentUser.ATenant();

        await using var addDb = fixture.CreateContext(user, new SaveFails());
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            new AddProductionStageCommandHandler(addDb).Handle(
                new AddProductionStageCommand("P19"),
                CancellationToken.None
            )
        );

        await using var saveDb = fixture.CreateContext(user, new SaveFails());
        // Fails if: either handler answers DuplicateName for any DbUpdateException instead of asking the database
        // whether the name is taken and rethrowing when it is not.
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            new SaveProductionStageCommandHandler(saveDb).Handle(
                new SaveProductionStageCommand(null, "P19", 1, StageColor.Orange),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public void ABlankOrOverlongName_IsRefused()
    {
        var validator = new AddProductionStageCommandValidator(new FakeLocalizer());

        // Fails if: the validator drops the not-empty rule, or moves the cap off ProductionStage.NameMaxLength (either way).
        validator.TestValidate(new AddProductionStageCommand("   ")).ShouldHaveValidationErrorFor(x => x.Name);
        validator
            .TestValidate(new AddProductionStageCommand(new string('x', ProductionStage.NameMaxLength + 1)))
            .ShouldHaveValidationErrorFor(x => x.Name);
        validator.TestValidate(new AddProductionStageCommand("P19")).ShouldNotHaveAnyValidationErrors();
        validator
            .TestValidate(new AddProductionStageCommand(new string('x', ProductionStage.NameMaxLength)))
            .ShouldNotHaveAnyValidationErrors();
    }
}
