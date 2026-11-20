using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A stage lost its "Kullanımda" switch and a piece gained the name of a stage deleted under it: what the migration does
/// to the stages that were turned off, and what taking it back does to every stage.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class StageDeletionMigrationTests(SqlServerFixture fixture)
{
    /// <summary>The migration just before <c>RetiredStageName</c>.</summary>
    private const string Before = "20261105151241_DhlParcelsSetAside";

    /// <summary>
    /// A stage the tenant turned off stays, as an ordinary one: the customer deletes them one by one from the settings
    /// row, not the migration.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheMigration_KeepsAStageTurnedOff_AsAnOrdinaryStage()
    {
        await using var database = await OwnDatabase.MigratedToAsync(fixture, Before);
        await database.ExecuteAsync(
            """
            ALTER TABLE [ProductionStages] NOCHECK CONSTRAINT ALL;
            INSERT INTO [ProductionStages] ([TenantId], [Name], [SortOrder], [Color], [IsActive], [Created])
            VALUES (7, N'01/11 PUNTA', 0, 1, 0, SYSDATETIMEOFFSET()),
                   (7, N'P18', 1, 1, 1, SYSDATETIMEOFFSET());
            """
        );

        await using (var db = database.CreateContext(FakeCurrentUser.SuperAdmin()))
            await db.Database.GetService<IMigrator>().MigrateAsync();

        // Fails if: the migration deletes the stages that were turned off (the owner chose to leave them).
        Assert.Equal(
            ["01/11 PUNTA", "P18"],
            await database.ReadStringsAsync("SELECT [Name] FROM [ProductionStages] ORDER BY [Name]")
        );
        Assert.Equal(
            ["RetiredStageName"],
            await database.ReadStringsAsync(
                "SELECT [name] FROM sys.columns WHERE object_id = OBJECT_ID(N'TrackedOrderLines') AND [name] = N'RetiredStageName'"
            )
        );
    }

    /// <summary>Taken back, the switch returns turned on for every stage: a stage that was never turned off must not vanish.</summary>
    [RequiresDockerFact]
    public async Task TakingTheMigrationBack_TurnsEveryStageOn()
    {
        await using var database = await OwnDatabase.MigratedAsync(fixture);
        await database.ExecuteAsync(
            """
            ALTER TABLE [ProductionStages] NOCHECK CONSTRAINT ALL;
            INSERT INTO [ProductionStages] ([TenantId], [Name], [SortOrder], [Color], [Created])
            VALUES (7, N'P18', 0, 1, SYSDATETIMEOFFSET());
            """
        );

        await using (var db = database.CreateContext(FakeCurrentUser.SuperAdmin()))
            await db.Database.GetService<IMigrator>().MigrateAsync(Before);

        // Fails if: Down re-adds IsActive with EF's generated defaultValue: false.
        Assert.Equal(
            ["P18 1"],
            await database.ReadStringsAsync("SELECT CONCAT([Name], N' ', CAST([IsActive] AS int)) FROM [ProductionStages]")
        );
    }
}
