using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A database of a test's own in the fixture's container, dropped when disposed: for a test that changes the whole
/// database or what all of it holds, such as its settings, its statistics, its migrations or the tenants a job finds.
/// </summary>
/// <remarks>
/// <para>Made as the fixture's own database is (<see cref="SqlServerFixture.CreateDatabaseAsync"/>), under PROD's
/// collation, and asserted as it is (<see cref="SqlServerFixture.AssertAsProdAsync"/>) once its tables are in. It holds no
/// tenant, not even tenant 1 (<see cref="FakeCurrentUser.DefaultTenant"/>), whose row only the fixture's own database is
/// given: a test here makes every tenant it writes rows for, the default session's included.</para>
/// <para>A drop that fails is handed to the fixture, which reports it when the collection ends: thrown from
/// <see cref="DisposeAsync"/>, it would take the place of the failure of the test that was disposing it.</para>
/// </remarks>
internal sealed class OwnDatabase : IAsyncDisposable
{
    private readonly SqlServerFixture _fixture;
    private readonly string _name;

    private OwnDatabase(SqlServerFixture fixture, string name, string connectionString)
    {
        _fixture = fixture;
        _name = name;
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    /// <summary>A database created from the model, as the fixture's is.</summary>
    public static Task<OwnDatabase> FromModelAsync(SqlServerFixture fixture) =>
        CreateAsync(fixture, database => database.EnsureCreatedAsync());

    /// <summary>A database migrated to the latest migration, as PROD's is.</summary>
    public static Task<OwnDatabase> MigratedAsync(SqlServerFixture fixture) =>
        CreateAsync(fixture, database => database.MigrateAsync());

    /// <summary>
    /// A database migrated as far as <paramref name="targetMigration"/> and no further: for a test that writes rows as
    /// that migration left the schema, then runs the next one over them.
    /// </summary>
    public static Task<OwnDatabase> MigratedToAsync(SqlServerFixture fixture, string targetMigration) =>
        CreateAsync(fixture, database => database.GetService<IMigrator>().MigrateAsync(targetMigration));

    private static async Task<OwnDatabase> CreateAsync(SqlServerFixture fixture, Func<DatabaseFacade, Task> create)
    {
        var name = $"Own_{Guid.NewGuid():N}";
        var database = new OwnDatabase(
            fixture,
            name,
            await SqlServerFixture.CreateDatabaseAsync(fixture.ConnectionString, name)
        );
        try
        {
            await using (var db = database.CreateContext(FakeCurrentUser.SuperAdmin()))
                await create(db.Database);
            await SqlServerFixture.AssertAsProdAsync(database.ConnectionString);
            return database;
        }
        catch
        {
            // The caller has nothing to dispose, so the half-made database goes here.
            await database.DisposeAsync();
            throw;
        }
    }

    /// <summary>A context on this database, in <paramref name="asUser"/>'s scope, as the fixture's own are.</summary>
    public ApplicationDbContext CreateContext(ICurrentUser asUser, params IInterceptor[] more) =>
        SqlServerFixture.CreateContext(ConnectionString, asUser, more);

    /// <summary>Runs one statement on this database, for a test that writes rows the model no longer can.</summary>
    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The first column of every row a statement returns, as text.</summary>
    public async Task<List<string>> ReadStringsAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
            rows.Add(reader.GetString(0));
        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            // A pooled connection still holds the database open.
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            await using var drop = new SqlCommand(
                $"""
                IF DB_ID(N'{_name}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{_name}];
                END
                """,
                connection
            );
            await drop.ExecuteNonQueryAsync();
        }
        catch (Exception failure)
        {
            _fixture.CouldNotDrop(_name, failure);
        }
    }
}
