using System.Collections.Concurrent;
using DotNet.Testcontainers.Builders;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Testcontainers.MsSql;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A throwaway SQL Server for the tests that have to run real SQL.
/// </summary>
/// <remarks>
/// <para><b>Why a real server.</b> The rate snapshot is read with hand-written SQL —
/// <c>CROSS APPLY … TOP (n)</c> over <c>STRING_SPLIT</c> — because EF cannot express top-N-per-group.
/// No in-memory or SQLite provider runs it, so a query bug there is invisible until it reaches a tenant,
/// where it looks like a dead feed rather than a mistake in a string.</para>
///
/// <para><b>Why it skips instead of failing.</b> Docker is not on every machine that runs
/// <c>dotnet test</c>. A fixture that threw would turn "no Docker" into a wall of red and teach people
/// to ignore the suite. <see cref="RequiresDockerFactAttribute"/> marks these tests skipped instead,
/// so the rest of the suite still means something — at the cost that a green run does not prove the
/// SQL ran. Check the skip count before trusting it.</para>
///
/// <para><b>The skip is decided before the fixture exists, and it has to be.</b> xUnit reads
/// <c>Skip</c> while it is discovering tests, which is before any collection fixture is constructed —
/// so a flag this class sets when the container fails to start is always still null when the question
/// is asked. It was: with Docker stopped, nine tests ran against an unstarted container and
/// <c>dotnet test</c> went red, which is precisely the wall this was written to avoid.
/// <see cref="DockerEndpoint"/> answers it instead, by looking for the socket.</para>
///
/// <para><b>PROD's collation.</b> A text column compares, sorts and is searched under its database's
/// collation, and a temp table's under <c>tempdb</c>'s, which is the server's. The container's default,
/// <c>SQL_Latin1_General_CP1_CI_AS</c>, is not PROD's, and it parts from PROD's on Turkish case
/// (<c>İ</c>/<c>i</c>, <c>I</c>/<c>ı</c>), so a test there could pass where PROD answers otherwise. The server
/// is therefore started under <see cref="Collation"/>, for <c>tempdb</c>, and every database in it is created
/// under it too (<see cref="CreateDatabaseAsync"/>): the fixture's own database (never <c>master</c>) and any
/// a test makes for itself (<see cref="OwnDatabase"/>). Each is asserted as it is made
/// (<see cref="AssertAsProdAsync"/>).</para>
/// </remarks>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // The assertions compare with this constant, so only the tests that type Turkish case can tell it is wrong.
    /// <summary>
    /// PROD's collation, its server's and its database's: what every text column without one of its own
    /// compares under, and every temp table.
    /// </summary>
    /// <remarks>
    /// Read on KuyumSmartTest, which runs on PROD's server: the server, the database and <c>tempdb</c> are all
    /// <c>Turkish_CI_AS</c>.
    /// </remarks>
    public const string Collation = "Turkish_CI_AS";

    /// <summary>The fixture's database, created from the model in <see cref="InitializeAsync"/>.</summary>
    private const string Database = "KuyumSmartTests";

    // Same major version as the shared server the app runs on (SQL Server 2022), pinned to a tag so a
    // green run today means the same thing tomorrow.
    private const string Image = "mcr.microsoft.com/mssql/server:2022-CU26-GDR1-ubuntu-22.04";

    // What SQL Server logs once it runs under MSSQL_COLLATION, and how long it is given to.
    private const string CollationChanged = "The default collation was successfully changed";
    private static readonly TimeSpan CollationWait = TimeSpan.FromMinutes(2);

    // The module's own readiness check waits until the server answers a query, not merely until the port
    // opens. That is not enough under MSSQL_COLLATION: SQL Server answers queries first and changes its
    // collation, tempdb's with it, a few seconds later. So the container is ready only once SQL Server logs
    // the change done.
    private readonly MsSqlContainer _container = new MsSqlBuilder(Image)
        .WithEnvironment("MSSQL_COLLATION", Collation)
        .WithWaitStrategy(
            Wait.ForUnixContainer().UntilMessageIsLogged(CollationChanged, wait => wait.WithTimeout(CollationWait))
        )
        .Build();

    /// <summary>Databases a test made and could not drop, reported when the collection ends.</summary>
    private readonly ConcurrentQueue<Exception> _undropped = new();

    /// <summary>
    /// Starts the container and creates the fixture's database from the model, under PROD's collation.
    /// </summary>
    /// <remarks>
    /// <para>Nothing is caught but the wait's timeout, which is said again with what it waited for. A
    /// machine with no Docker never reaches here — its tests were skipped at discovery — so a failure at
    /// this point is Docker present and something else wrong: an unpullable image, a daemon shutting
    /// down, a full disk. That is a real failure and reads better as one than as a silent skip.</para>
    ///
    /// <para>An image or builder change that undid PROD's collation fails every SQL test at once, here,
    /// rather than whichever compares a Turkish letter or waits on a lock.</para>
    /// </remarks>
    public async Task InitializeAsync()
    {
        try
        {
            await _container.StartAsync();
        }
        catch (TimeoutException timeout)
        {
            throw new TimeoutException(
                $"{Image} did not log \"{CollationChanged}\" within {CollationWait.TotalSeconds:0} seconds of "
                    + $"starting under MSSQL_COLLATION={Collation}, so the server never said it runs under PROD's "
                    + "collation. An image that words the line otherwise needs the new words here.",
                timeout
            );
        }

        ConnectionString = await CreateDatabaseAsync(_container.GetConnectionString(), Database);

        await using (var db = CreateContext())
            await db.Database.EnsureCreatedAsync();

        await AssertAsProdAsync(ConnectionString);
        await SeedDefaultTenantAsync();
    }

    /// <summary>
    /// Writes the row of <see cref="FakeCurrentUser.DefaultTenant"/>, the tenant the default session stands in, under
    /// that id, unless it is there.
    /// </summary>
    /// <remarks>
    /// <para>Every class that seeds through the default session writes stores, drawers and accounts for this tenant,
    /// each with a foreign key to its row, so the row is the fixture's to hold rather than the first class's to make.
    /// It was the first class's: each made a tenant when it found none, and took the id it got for tenant 1. A tenant
    /// added in a transaction that rolls back still spends its identity value, and one a class deletes after itself
    /// takes its id with it, so a run that opened with such a class left the next tenant past 1 and every store for
    /// tenant 1 refused, and only the whole suite's order hid it.</para>
    /// <para>The id is written, not drawn (<c>IDENTITY_INSERT</c>), and the identity carries on past it, so a tenant a
    /// test makes for itself is never this one. Only the bare row: a class that needs its settings or its plan writes
    /// them itself.</para>
    /// </remarks>
    private async Task SeedDefaultTenantAsync()
    {
        await using var db = CreateContext(DataScope.Platform);
        if (await db.Tenants.WithDeleted().AnyAsync(t => t.Id == FakeCurrentUser.DefaultTenant))
            return;

        // One transaction, so the switch and the insert share a connection: IDENTITY_INSERT is per session, and is
        // switched off again whatever the insert did, so the connection goes back to the pool as it came.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT [Tenants] ON;");
        try
        {
            db.Tenants.Add(new Tenant { Id = FakeCurrentUser.DefaultTenant, Name = "Goldman" });
            await db.SaveChangesAsync();
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT [Tenants] OFF;");
        }
        await transaction.CommitAsync();
    }

    /// <summary>
    /// Creates an empty database on the server <paramref name="connectionString"/> reaches, under
    /// <see cref="Collation"/>, and returns a connection string to it.
    /// </summary>
    /// <remarks>
    /// A <c>CREATE DATABASE</c> of this class's own, so the database is as PROD's is: under PROD's collation
    /// whenever it is made, and with readers that wait for a writer's lock. EF, asked to create a database,
    /// takes the server's collation and turns <c>READ_COMMITTED_SNAPSHOT</c> on, which PROD runs without
    /// (<c>EXCHANGE-RATE-SERVICE.md</c>), and a test of a lock would then pass where PROD waits. EF adds the
    /// tables, or migrates, into the database made here.
    /// </remarks>
    internal static async Task<string> CreateDatabaseAsync(string connectionString, string name)
    {
        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var create = new SqlCommand($"CREATE DATABASE [{name}] COLLATE {Collation};", connection);
            await create.ExecuteNonQueryAsync();
        }

        return new SqlConnectionStringBuilder(connectionString) { InitialCatalog = name }.ConnectionString;
    }

    /// <summary>
    /// Throws unless the database <paramref name="connectionString"/> names is as PROD's is: it, its server and
    /// <c>tempdb</c> under <see cref="Collation"/>, and its readers waiting for locks rather than reading row
    /// versions.
    /// </summary>
    internal static async Task AssertAsProdAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var read = new SqlCommand(
            """
            SELECT DB_NAME(),
                   CAST(SERVERPROPERTY('Collation') AS nvarchar(128)),
                   CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS nvarchar(128)),
                   CAST(DATABASEPROPERTYEX(N'tempdb', 'Collation') AS nvarchar(128)),
                   (SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID())
            """,
            connection
        );
        await using var reader = await read.ExecuteReaderAsync();
        await reader.ReadAsync();
        var name = reader.GetString(0);
        var (server, database, tempdb) = (reader.GetString(1), reader.GetString(2), reader.GetString(3));
        if (server != Collation || database != Collation || tempdb != Collation)
            throw new InvalidOperationException(
                $"The test server is not under PROD's collation, {Collation}: the server is {server}, "
                    + $"the database {name} {database}, tempdb {tempdb}."
            );
        if (reader.GetBoolean(4))
            throw new InvalidOperationException(
                $"The test database {name} reads row versions (READ_COMMITTED_SNAPSHOT ON); PROD's readers wait "
                    + "for locks."
            );
    }

    /// <summary>
    /// Keeps the failure to drop a database a test made, for <see cref="DisposeAsync"/> to report: thrown where
    /// the test disposes it, it would take the place of the test's own failure.
    /// </summary>
    internal void CouldNotDrop(string database, Exception failure) =>
        _undropped.Enqueue(
            new InvalidOperationException($"The test database {database} could not be dropped.", failure)
        );

    /// <summary>A context on the fixture's database. The caller disposes it.</summary>
    /// <param name="asUser">
    /// Whose session the context's global filters answer for. Defaults to <see cref="FakeCurrentUser"/>
    /// — a TenantAdmin on tenant 1 — which is what every test that only seeds and reads back wants.
    /// A tenant-isolation test needs the other tenant, and a SuperAdmin one needs no tenant at all, and
    /// neither can be expressed by a fixture that decides this for them.
    /// </param>
    /// <remarks>
    /// <para>The session's data scope is the one the request pipeline would give it
    /// (<see cref="TestDataScope.Of(ICurrentUser)"/>): its tenant, the platform for a SuperAdmin with none,
    /// and nothing for anyone else.</para>
    ///
    /// <para>The context stamps a handler's new rows — a drawer movement, a balance opened on first arrival —
    /// with the scope's tenant exactly as it does in production; rows a test seeds with an explicit tenant keep
    /// it. It carries the app's <see cref="SoftDeleteInterceptor"/>, so a removed store or tenant is soft-deleted
    /// and cascades as it does in production, rather than hard-deleted past everything that hangs off it. And a
    /// <see cref="CreatedStamp"/>, so no row is saved with the year one for its creation.</para>
    /// </remarks>
    /// <param name="more">An interceptor of the app's the test is about, run after these two.</param>
    public ApplicationDbContext CreateContext(ICurrentUser? asUser = null, params IInterceptor[] more)
    {
        var user = asUser ?? new FakeCurrentUser();
        return Create(ConnectionString, TestDataScope.Of(user), user, more);
    }

    /// <summary>A context in <paramref name="scope"/>, for a test about the scope itself.</summary>
    /// <param name="scope">Whose rows the context's global filters answer for.</param>
    /// <param name="more">An interceptor of the app's the test is about.</param>
    /// <remarks>The session behind it, which only the soft-delete stamp reads, is the default one.</remarks>
    public ApplicationDbContext CreateContext(DataScope scope, params IInterceptor[] more) =>
        Create(ConnectionString, TestDataScope.Of(scope), new FakeCurrentUser(), more);

    /// <summary>
    /// The same context on another database of the container — one a test made for itself
    /// (<see cref="OwnDatabase"/>).
    /// </summary>
    public static ApplicationDbContext CreateContext(
        string connectionString,
        ICurrentUser asUser,
        params IInterceptor[] more
    ) => Create(connectionString, TestDataScope.Of(asUser), asUser, more);

    private static ApplicationDbContext Create(
        string connectionString,
        IDataScope scope,
        ICurrentUser user,
        IInterceptor[] more
    )
    {
        IInterceptor[] interceptors =
        [
            new SoftDeleteInterceptor(TimeProvider.System, user),
            new CreatedStamp(),
            .. more,
        ];
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .AddInterceptors(interceptors)
            .Options;

        return new ApplicationDbContext(options, scope);
    }

    /// <summary>
    /// Stamps <see cref="IAuditableEntity.Created"/> on a new row that was given none — what the app's
    /// <see cref="AuditableEntityInterceptor"/> does for every row, in production.
    /// </summary>
    /// <remarks>
    /// Not that interceptor itself: it overwrites the stamp, and the report tests seed rows dated weeks back on
    /// purpose. Without any stamp a row's creation reads <see cref="DateTimeOffset.MinValue"/> — a moment
    /// production never writes, and one that cannot be read back from by so much as a minute (the closure check
    /// reads ikas from a tenant's oldest invoice, less an overlap).
    /// </remarks>
    private sealed class CreatedStamp : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Stamp(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result
        )
        {
            Stamp(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        private static void Stamp(DbContext? context)
        {
            if (context is null)
                return;

            var now = TimeProvider.System.GetUtcNow();
            foreach (var entry in context.ChangeTracker.Entries<IAuditableEntity>())
                if (entry.State == EntityState.Added && entry.Entity.Created == default)
                    entry.Entity.Created = now;
        }
    }

    /// <summary>
    /// The fixture's database's connection string, for a test that needs a raw second connection — asking a
    /// context for it would leave that context undisposed.
    /// </summary>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>Removes the container, then reports every database a test could not drop.</summary>
    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();

        if (!_undropped.IsEmpty)
            throw new AggregateException("Databases the tests made could not be dropped.", _undropped);
    }
}

/// <summary>Shares one container across every class in the collection — starting it is the slow part.</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "sql-server";
}

/// <summary>
/// A <see cref="FactAttribute"/> that reports skipped rather than failed when Docker is unreachable.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequiresDockerFactAttribute : FactAttribute
{
    public override string? Skip
    {
        get => DockerEndpoint.Missing is { } reason ? $"Docker unavailable: {reason}" : base.Skip;
        set => base.Skip = value;
    }
}

/// <summary>The same, for a <see cref="TheoryAttribute"/>: every case reports skipped when Docker is unreachable.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequiresDockerTheoryAttribute : TheoryAttribute
{
    public override string? Skip
    {
        get => DockerEndpoint.Missing is { } reason ? $"Docker unavailable: {reason}" : base.Skip;
        set => base.Skip = value;
    }
}

/// <summary>
/// Whether this machine has a Docker daemon to talk to, answered without talking to it.
/// </summary>
/// <remarks>
/// <para><b>Asked at discovery, so it cannot start anything.</b> xUnit v2 wants the skip decision
/// before a single test runs, which rules out "try the container and see". What is left is the socket
/// Testcontainers would connect through, and looking for it is cheap and does not need a daemon
/// running to answer.</para>
///
/// <para><b>Wrong in the harmless direction only.</b> An endpoint that exists but does not answer
/// still fails loudly — the fixture throws and the run is red, which is right, because Docker is
/// installed and something is broken. An exotic setup this list does not name reports Docker missing
/// and skips; setting <c>DOCKER_HOST</c> is the way to say otherwise, and it is honoured first.</para>
/// </remarks>
internal static class DockerEndpoint
{
    /// <summary>Why Docker looks unreachable, or <c>null</c> when an endpoint is there.</summary>
    internal static string? Missing => s_missing.Value;

    private static readonly Lazy<string?> s_missing = new(Probe);

    private static string? Probe()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_HOST")))
            return null;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string[] endpoints = OperatingSystem.IsWindows()
            ? [@"\\.\pipe\docker_engine", @"\\.\pipe\dockerDesktopLinuxEngine"]
            :
            [
                "/var/run/docker.sock",
                Path.Combine(home, ".docker/run/docker.sock"),
                Path.Combine(home, ".colima/default/docker.sock"),
                Path.Combine(home, ".rd/docker.sock"),
            ];

        return endpoints.Any(File.Exists) ? null : "no docker socket and no DOCKER_HOST";
    }
}
