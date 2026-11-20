using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Setup.AddProductionStage;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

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

        var result = await AddAsync(user, "p18");

        // Fails if: the add path updates or upserts the stage it collides with.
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

        // Fails if: Save stops asking NameTakenAsync with its own id excepted.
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

    [Fact]
    public void ABlankOrOverlongName_IsRefused()
    {
        var validator = new AddProductionStageCommandValidator(new FakeLocalizer());

        // Fails if: the validator drops the not-empty rule or the ProductionStage.NameMaxLength cap.
        validator.TestValidate(new AddProductionStageCommand("   ")).ShouldHaveValidationErrorFor(x => x.Name);
        validator
            .TestValidate(new AddProductionStageCommand(new string('x', ProductionStage.NameMaxLength + 1)))
            .ShouldHaveValidationErrorFor(x => x.Name);
        validator.TestValidate(new AddProductionStageCommand("P19")).ShouldNotHaveAnyValidationErrors();
    }
}
