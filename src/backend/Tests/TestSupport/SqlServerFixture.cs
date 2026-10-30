using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Data.Interceptors;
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
/// </remarks>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // Same major version as the shared server the app runs on (SQL Server 2022), pinned to a tag so a
    // green run today means the same thing tomorrow. The module's own readiness check waits until the
    // server answers a query, not merely until the port opens.
    private readonly MsSqlContainer _container = new MsSqlBuilder(
        "mcr.microsoft.com/mssql/server:2022-CU26-GDR1-ubuntu-22.04"
    ).Build();

    /// <summary>
    /// Starts the container.
    /// </summary>
    /// <remarks>
    /// Nothing is caught. A machine with no Docker never reaches here — its tests were skipped at
    /// discovery — so a failure at this point is Docker present and something else wrong: an
    /// unpullable image, a daemon shutting down, a full disk. That is a real failure and reads better
    /// as one than as a silent skip.
    /// </remarks>
    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var db = CreateContext();
        await db.Database.EnsureCreatedAsync();
    }

    /// <summary>A context on the container's database. The caller disposes it.</summary>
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
    /// <para>Carries the app's own <see cref="TenantEntityInterceptor"/>, so a handler that adds rows — a
    /// drawer movement, a balance opened on first arrival — stamps them with the session's tenant exactly
    /// as it does in production. Rows a test seeds with an explicit tenant keep it. And its
    /// <see cref="SoftDeleteInterceptor"/>, so a removed store or tenant is soft-deleted and cascades as it
    /// does in production, rather than hard-deleted past everything that hangs off it. And a
    /// <see cref="CreatedStamp"/>, so no row is saved with the year one for its creation.</para>
    /// </remarks>
    /// <param name="more">An interceptor of the app's the test is about, run after these three.</param>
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
    /// (<see cref="TurkishDatabase"/>).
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
            new TenantEntityInterceptor(scope),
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
    /// The container's connection string, for a test that needs a raw second connection — asking a
    /// context for it would leave that context undisposed.
    /// </summary>
    public string ConnectionString => _container.GetConnectionString();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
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
