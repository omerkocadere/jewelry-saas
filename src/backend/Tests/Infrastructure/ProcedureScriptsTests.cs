using System.Text.RegularExpressions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Infrastructure;

/// <summary>
/// The stored procedures are deployed by the migrations; <c>Scripts/*.sql</c> holds their current text, read and edited
/// there. A database migrated to the latest migration has exactly the scripts' procedures, each as its script holds it,
/// so a change to a script without the migration that deploys it — or the other way round — fails here.
/// </summary>
[Collection(SqlServerCollection.Name)]
public partial class ProcedureScriptsTests(SqlServerFixture fixture)
{
    /// <remarks>
    /// The fixture's own database is created from the model, so this one is migrated, in the same container. A
    /// procedure keeps the SET options it was created under, and one without QUOTED_IDENTIFIER fails at its first
    /// INSERT into a table with a filtered index (error 1934), so both options are asked of each.
    /// </remarks>
    [RequiresDockerFact]
    public async Task The_migrations_deploy_every_script_procedure_as_the_script_holds_it()
    {
        var scripts = ScriptProcedures();
        var database = $"Migrated_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(fixture.ConnectionString)
        {
            InitialCatalog = database,
        }.ConnectionString;
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
            await using (var db = new ApplicationDbContext(options, TestDataScope.Of(DataScope.Platform)))
                await db.Database.MigrateAsync();

            var deployed = await DeployedAsync(connectionString);

            Assert.Equal(scripts.Keys.Order(), deployed.Keys.Order());
            foreach (var (name, script) in scripts)
            {
                var (definition, quotedIdentifier, ansiNulls) = deployed[name];
                var line = Difference(script, AsWritten(definition));
                Assert.True(line is null, $"{name} is not as its script holds it, first at line {line}");
                Assert.True(
                    quotedIdentifier && ansiNulls,
                    $"{name} was created without QUOTED_IDENTIFIER or ANSI_NULLS"
                );
            }
        }
        finally
        {
            await DropAsync(database);
        }
    }

    /// <summary>
    /// Each script's procedures, by name: its batch from <c>CREATE OR ALTER PROCEDURE</c> to the <c>GO</c>.
    /// </summary>
    private static Dictionary<string, string> ScriptProcedures()
    {
        var folder = Path.Combine(RepositoryRoot.Path, "src", "backend", "Infrastructure", "Data", "Scripts");
        var procedures = new Dictionary<string, string>();
        foreach (var script in Directory.GetFiles(folder, "*.sql"))
        {
            foreach (var batch in BatchSeparator().Split(File.ReadAllText(script)))
                if (CreateProcedure().Match(batch) is { Success: true } create)
                    procedures.Add(create.Groups["name"].Value, batch[create.Index..]);
        }
        return procedures;
    }

    /// <summary>Every procedure of <c>dbo</c> the database has, with what it was created as.</summary>
    private static async Task<
        Dictionary<string, (string Definition, bool QuotedIdentifier, bool AnsiNulls)>
    > DeployedAsync(string connectionString)
    {
        var deployed = new Dictionary<string, (string, bool, bool)>();
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var select = new SqlCommand(
            """
            SELECT p.name, OBJECT_DEFINITION(p.object_id),
                   CAST(OBJECTPROPERTY(p.object_id, 'ExecIsQuotedIdentOn') AS bit),
                   CAST(OBJECTPROPERTY(p.object_id, 'ExecIsAnsiNullsOn') AS bit)
            FROM sys.procedures p
            WHERE p.schema_id = SCHEMA_ID(N'dbo') AND p.is_ms_shipped = 0
            """,
            connection
        );
        await using var reader = await select.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            deployed[reader.GetString(0)] = (reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3));
        return deployed;
    }

    /// <summary>
    /// The text as it was sent: SQL Server stores <c>CREATE OR ALTER PROCEDURE</c> as <c>CREATE   PROCEDURE</c>, and
    /// changes nothing else.
    /// </summary>
    private static string AsWritten(string definition) =>
        StoredCreate().Replace(definition, "CREATE OR ALTER PROCEDURE", 1);

    /// <summary>
    /// The first line, counted from one, at which the two texts differ — line endings and trailing whitespace
    /// aside — or none.
    /// </summary>
    private static int? Difference(string expected, string actual)
    {
        var want = Lines(expected);
        var have = Lines(actual);
        for (var i = 0; i < Math.Max(want.Length, have.Length); i++)
            if (i >= want.Length || i >= have.Length || want[i] != have[i])
                return i + 1;
        return null;
    }

    private static string[] Lines(string text) =>
        text.Replace("\r\n", "\n").TrimEnd().Split('\n').Select(line => line.TrimEnd()).ToArray();

    private async Task DropAsync(string database)
    {
        SqlConnection.ClearAllPools();
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var drop = new SqlCommand(
            $"""
            IF DB_ID(N'{database}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{database}];
            END
            """,
            connection
        );
        await drop.ExecuteNonQueryAsync();
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex BatchSeparator();

    [GeneratedRegex(@"CREATE OR ALTER PROCEDURE \[dbo\]\.\[(?<name>\w+)\]")]
    private static partial Regex CreateProcedure();

    [GeneratedRegex(@"\ACREATE\s+PROCEDURE")]
    private static partial Regex StoredCreate();
}
