using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A database of its own in the fixture's container, created from the model under PROD's collation,
/// <see cref="Collation"/>. Dropped when disposed.
/// </summary>
/// <remarks>
/// The fixture's own database takes the container's server collation, <c>SQL_Latin1_General_CP1_CI_AS</c>, under
/// which <c>İ</c>, <c>i</c> and <c>ı</c> compare otherwise than they do on PROD. A test about what a text column's
/// <c>=</c> matches there runs here instead.
/// </remarks>
internal sealed class TurkishDatabase : IAsyncDisposable
{
    /// <summary>
    /// PROD's and KuyumSmartTest's database collation, which every text column without its own takes.
    /// </summary>
    public const string Collation = "Turkish_CI_AS";

    private readonly SqlServerFixture _fixture;
    private readonly string _name;

    private TurkishDatabase(SqlServerFixture fixture, string name)
    {
        _fixture = fixture;
        _name = name;
        ConnectionString = new SqlConnectionStringBuilder(fixture.ConnectionString)
        {
            InitialCatalog = name,
        }.ConnectionString;
    }

    public string ConnectionString { get; }

    public static async Task<TurkishDatabase> CreateAsync(SqlServerFixture fixture)
    {
        var database = new TurkishDatabase(fixture, $"Turkish_{Guid.NewGuid():N}");
        await using (var connection = new SqlConnection(fixture.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new SqlCommand(
                $"CREATE DATABASE [{database._name}] COLLATE {Collation};",
                connection
            );
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            await using var db = SqlServerFixture.CreateContext(
                database.ConnectionString,
                FakeCurrentUser.SuperAdmin()
            );
            await db.Database.EnsureCreatedAsync();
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

    public async ValueTask DisposeAsync()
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
}
