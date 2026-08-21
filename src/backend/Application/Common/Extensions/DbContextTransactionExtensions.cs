using KuyumSmart.Application.Common.Interfaces;

namespace KuyumSmart.Application.Common.Extensions;

/// <summary>
/// Shared "manual transaction through the execution strategy" boilerplate used by every handler that must
/// write more than one <c>SaveChanges</c>-worth of related entities atomically (e.g. an aggregate root plus a
/// dependent that needs the root's IDENTITY id). SQL Server connection resiliency (<c>EnableRetryOnFailure</c>)
/// already retries a *single* <c>SaveChanges</c> call transparently; a hand-managed transaction needs the
/// execution-strategy wrapper too, since EF refuses a user-initiated transaction that isn't retry-aware.
/// </summary>
public static class DbContextTransactionExtensions
{
    /// <summary>
    /// Runs <paramref name="action"/> inside a transaction wrapped by the execution strategy, committing only
    /// when it returns a successful <see cref="Result{TValue}"/> — a failure path inside <paramref name="action"/>
    /// lets the transaction roll back via disposal instead of persisting a partial write.
    /// </summary>
    /// <remarks>
    /// <paramref name="action"/> must be side-effect-free outside the database (e.g. no external API calls) —
    /// the execution strategy may replay it on a transient connection fault.
    /// <see cref="Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker.Clear"/> runs before each attempt
    /// so a replay can't double-insert entities tracked by a failed prior attempt.
    /// </remarks>
    public static async Task<Result<TValue>> ExecuteInTransactionAsync<TValue>(
        this IApplicationDbContext dbContext,
        Func<CancellationToken, Task<Result<TValue>>> action,
        CancellationToken cancellationToken
    )
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            dbContext.ChangeTracker.Clear();

            await using var transaction = await dbContext.BeginTransactionAsync(cancellationToken);

            var result = await action(cancellationToken);
            if (result.IsSuccess)
                await transaction.CommitAsync(cancellationToken);

            return result;
        });
    }

    /// <summary>
    /// Valueless overload of <see cref="ExecuteInTransactionAsync{TValue}"/>, for the handlers whose atomic unit
    /// produces no value — a reorder that renumbers a block and then writes the moved row, say. Delegates rather
    /// than duplicating the strategy dance; the placeholder value is discarded.
    /// </summary>
    public static async Task<Result> ExecuteInTransactionAsync(
        this IApplicationDbContext dbContext,
        Func<CancellationToken, Task<Result>> action,
        CancellationToken cancellationToken
    )
    {
        var result = await dbContext.ExecuteInTransactionAsync<byte>(
            async ct =>
            {
                var inner = await action(ct);
                return inner.IsSuccess ? Result.Success<byte>(default) : Result.Failure<byte>(inner.Error);
            },
            cancellationToken
        );

        return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
    }
}
