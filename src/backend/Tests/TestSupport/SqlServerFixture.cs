using DotNet.Testcontainers.Builders;
using KuyumSmart.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A throwaway SQL Server for the tests that have to run real SQL.
/// </summary>
/// <remarks>
/// <para><b>Why a real server.</b> The rate snapshot is read with hand-written SQL —
/// <c>CROSS APPLY … TOP (n)</c> over <c>STRING_SPLIT</c> — because EF cannot express top-N-per-group.
/// No in-memory or SQLite provider runs it, so a query bug there is invisible until it reaches a shop,
/// where it looks like a dead feed rather than a mistake in a string.</para>
///
/// <para><b>Why it skips instead of failing.</b> Docker is not on every machine that runs
/// <c>dotnet test</c>. A fixture that threw would turn "no Docker" into a wall of red and teach people
/// to ignore the suite. <see cref="RequiresDockerFactAttribute"/> marks these tests skipped instead,
/// so the rest of the suite still means something — at the cost that a green run does not prove the
/// SQL ran. Check the skip count before trusting it.</para>
/// </remarks>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder()
        .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(1433))
        .Build();

    /// <summary>Whether the container started; false when Docker is unreachable.</summary>
    public bool IsAvailable { get; private set; }

    public async Task InitializeAsync()
    {
        try
        {
            await _container.StartAsync();

            await using var db = CreateContext();
            await db.Database.EnsureCreatedAsync();

            IsAvailable = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Docker absent, daemon down, image unpullable. Recorded rather than thrown so the
            // dependent tests report as skipped.
            RequiresDockerFactAttribute.Unavailable = ex.Message;
        }
    }

    /// <summary>A context on the container's database. The caller disposes it.</summary>
    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_container.GetConnectionString())
            .Options;

        return new ApplicationDbContext(options, new FakeCurrentUser());
    }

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
    /// <summary>Set by <see cref="SqlServerFixture"/> when the container could not start.</summary>
    internal static string? Unavailable;

    public override string? Skip
    {
        get => Unavailable is null ? base.Skip : $"Docker unavailable: {Unavailable}";
        set => base.Skip = value;
    }
}
