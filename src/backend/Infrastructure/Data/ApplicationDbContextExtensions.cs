namespace KuyumSmart.Infrastructure.Data;

/// <summary>
/// Provider-aware data-access helpers that don't fit the typical entity-CRUD shape and would
/// otherwise bloat <see cref="ApplicationDbContext"/>. Extension methods keep the call site
/// (<c>dbContext.IncrementSessionVersionAsync(...)</c>) ergonomic without coupling extra
/// concerns into the DbContext class itself.
/// </summary>
public static class ApplicationDbContextExtensions
{
    /// <summary>
    /// Atomically performs <c>SessionVersion = SessionVersion + 1</c> for the given user and
    /// returns the new value in a single round-trip.
    /// <para>
    /// The atomic returning-syntax (SQL Server <c>OUTPUT INSERTED</c>, PostgreSQL
    /// <c>RETURNING</c>) closes the race window where two concurrent logins could read the
    /// same post-increment value and end up sharing the same cookie version.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <b>On a context in the bumped account's own scope</b>: its tenant's, or the platform's for an account
    /// without one. The write is the account's, and neither caller stands there: a login is anonymous, and an
    /// impersonation's exit runs in the tenant. <c>IdentityDirectory.IncrementSessionVersionAsync</c> opens that scope
    /// and calls this on its context.
    /// </remarks>
    /// <exception cref="InvalidOperationException">No row matched (user deleted concurrently).</exception>
    /// <exception cref="NotSupportedException">Database provider has no implemented branch.</exception>
    public static async Task<long> IncrementSessionVersionAsync(
        this ApplicationDbContext dbContext,
        int userId,
        CancellationToken cancellationToken = default
    )
    {
        var database = dbContext.Database;
        var provider = database.ProviderName;

        if (database.IsSqlServer())
        {
            var result = await database
                .SqlQuery<long>(
                    $"UPDATE AspNetUsers SET SessionVersion = SessionVersion + 1 OUTPUT INSERTED.SessionVersion WHERE Id = {userId}"
                )
                .ToListAsync(cancellationToken);

            return EnsureSingle(result, userId);
        }

        // String-based detection avoids taking a NuGet dependency on Npgsql.EntityFrameworkCore.PostgreSQL
        // in the Infrastructure project; the SQL Server package is the only one currently referenced.
        if (provider?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            var result = await database
                .SqlQuery<long>(
                    $"UPDATE \"AspNetUsers\" SET \"SessionVersion\" = \"SessionVersion\" + 1 WHERE \"Id\" = {userId} RETURNING \"SessionVersion\""
                )
                .ToListAsync(cancellationToken);

            return EnsureSingle(result, userId);
        }

        throw new NotSupportedException(
            $"Database provider '{provider}' does not support atomic SessionVersion increment. "
                + $"Add the appropriate returning-syntax branch in {nameof(ApplicationDbContextExtensions)}."
        );
    }

    private static long EnsureSingle(IReadOnlyList<long> result, int userId)
    {
        if (result.Count == 0)
        {
            throw new InvalidOperationException(
                $"SessionVersion increment matched no row for userId={userId}. The user may have been deleted concurrently."
            );
        }

        return result[0];
    }
}
