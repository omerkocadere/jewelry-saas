using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A production stage's colour — the tenant's pick for its tag in the order list, which replaced the "ready to ship"
/// switch: kept as saved, held to the palette, and given to the stages that existed before it as the colour they wore.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class StageColorTests(SqlServerFixture fixture)
{
    private const string BeforeStageColor = "20261103084813_RemainingCollection";

    [RequiresDockerFact]
    public async Task AStage_KeepsTheColourItIsSavedWith_AndAnEditChangesIt()
    {
        var user = FakeCurrentUser.ATenant();
        int id;
        await using (var db = fixture.CreateContext(user))
        {
            var added = await new SaveProductionStageCommandHandler(db).Handle(
                new SaveProductionStageCommand(null, "Cila", 1, StageColor.Teal, true),
                CancellationToken.None
            );
            Assert.True(added.IsSuccess);
            id = added.Value;
        }

        await using (var db = fixture.CreateContext(user))
        {
            Assert.Equal(StageColor.Teal, (await db.ProductionStages.SingleAsync(s => s.Id == id)).Color);

            var edited = await new SaveProductionStageCommandHandler(db).Handle(
                new SaveProductionStageCommand(id, "Cila", 1, StageColor.Green, true),
                CancellationToken.None
            );
            Assert.True(edited.IsSuccess);
        }

        await using var read = fixture.CreateContext(user);
        Assert.Equal(StageColor.Green, (await read.ProductionStages.SingleAsync(s => s.Id == id)).Color);
    }

    [Fact]
    public void AColourOutsideThePalette_IsRefused()
    {
        var validator = new SaveProductionStageCommandValidator(new FakeLocalizer());

        validator.TestValidate(new SaveProductionStageCommand(null, "P18", 0, (StageColor)99, true))
            .ShouldHaveValidationErrorFor(c => c.Color);
        validator.TestValidate(new SaveProductionStageCommand(null, "P18", 0, (StageColor)0, true))
            .ShouldHaveValidationErrorFor(c => c.Color);
        validator.TestValidate(new SaveProductionStageCommand(null, "P18", 0, StageColor.Cyan, true))
            .ShouldNotHaveValidationErrorFor(c => c.Color);
    }

    /// <summary>
    /// A tenant's stages keep their look through the migration: the one marked "ready to ship" wore green, the others
    /// orange, and each is that colour afterwards.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheMigration_GivesAReadyToShipStageGreenAndTheOthersOrange()
    {
        await using var database = await OwnDatabase.MigratedToAsync(fixture, BeforeStageColor);
        await ExecuteAsync(
            database,
            """
            ALTER TABLE [ProductionStages] NOCHECK CONSTRAINT ALL;
            INSERT INTO [ProductionStages] ([TenantId], [Name], [SortOrder], [IsReadyToShip], [IsActive], [Created])
            VALUES (7, N'Sevke hazır', 0, 1, 1, SYSDATETIMEOFFSET()),
                   (7, N'Döküm', 1, 0, 1, SYSDATETIMEOFFSET()),
                   (8, N'Sevke hazır', 0, 1, 0, SYSDATETIMEOFFSET());
            """
        );

        await using (var db = database.CreateContext(FakeCurrentUser.SuperAdmin()))
            await db.Database.GetService<IMigrator>().MigrateAsync();

        Assert.Equal(
            ["7 Sevke hazır 2", "7 Döküm 1", "8 Sevke hazır 2"],
            await ReadAsync(database, "SELECT CONCAT([TenantId], N' ', [Name], N' ', [Color]) FROM [ProductionStages] ORDER BY [TenantId], [SortOrder]")
        );
    }

    /// <summary>Taken back, only green is "ready to ship" again: the other colours were never a flag.</summary>
    [RequiresDockerFact]
    public async Task TakingTheMigrationBack_MarksOnlyGreenReadyToShip()
    {
        await using var database = await OwnDatabase.MigratedToAsync(fixture, BeforeStageColor);
        await using (var db = database.CreateContext(FakeCurrentUser.SuperAdmin()))
            await db.Database.GetService<IMigrator>().MigrateAsync();
        await ExecuteAsync(
            database,
            """
            ALTER TABLE [ProductionStages] NOCHECK CONSTRAINT ALL;
            INSERT INTO [ProductionStages] ([TenantId], [Name], [SortOrder], [Color], [IsActive], [Created])
            VALUES (7, N'Sevke hazır', 0, 2, 1, SYSDATETIMEOFFSET()),
                   (7, N'Döküm', 1, 6, 1, SYSDATETIMEOFFSET());
            """
        );

        await using (var db = database.CreateContext(FakeCurrentUser.SuperAdmin()))
            await db.Database.GetService<IMigrator>().MigrateAsync(BeforeStageColor);

        Assert.Equal(
            ["Sevke hazır 1", "Döküm 0"],
            await ReadAsync(database, "SELECT CONCAT([Name], N' ', CAST([IsReadyToShip] AS int)) FROM [ProductionStages] ORDER BY [SortOrder]")
        );
    }

    private static async Task ExecuteAsync(OwnDatabase database, string sql)
    {
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> ReadAsync(OwnDatabase database, string sql)
    {
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
            rows.Add(reader.GetString(0));
        return rows;
    }
}
