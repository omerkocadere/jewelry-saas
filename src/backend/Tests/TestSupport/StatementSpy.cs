using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>One statement a context sent SQL Server, and the value each of its parameters carried.</summary>
/// <param name="Parameters">By name, without the <c>@</c>.</param>
internal sealed record SentStatement(string Sql, IReadOnlyDictionary<string, object?> Parameters);

/// <summary>Every statement a context sends SQL Server, as sent — for a test about what reached the database.</summary>
/// <remarks>
/// Records and passes on: nothing it sees is changed or held back. Thread-safe, since the contexts of several scopes
/// may share one.
/// </remarks>
internal sealed class StatementSpy : DbCommandInterceptor
{
    private readonly ConcurrentQueue<SentStatement> _sent = new();

    /// <summary>What was sent, in order.</summary>
    public IReadOnlyList<SentStatement> Sent => [.. _sent];

    /// <summary>Forgets what was sent so far, so the next look starts from the work after it.</summary>
    public void Clear() => _sent.Clear();

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result
    )
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result
    )
    {
        Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        Record(command);
        return ValueTask.FromResult(result);
    }

    private void Record(DbCommand command) =>
        _sent.Enqueue(
            new SentStatement(
                command.CommandText,
                command
                    .Parameters.Cast<DbParameter>()
                    .ToDictionary(p => p.ParameterName.TrimStart('@'), p => p.Value is DBNull ? null : p.Value)
            )
        );
}
