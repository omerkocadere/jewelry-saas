using System.Data.Common;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Marks <see cref="RateFeedWatcher"/>'s once-a-second poll, so tracing and the logs can leave it out: a
/// span a second with no request behind it was half of every span production sent to Grafana, and a log
/// line a second buried everything else in a development console. Tagging and recognising live together
/// here, as in <see cref="Background.HangfireSqlConnection"/>, so they can never drift apart.
/// </summary>
public static class RateFeedPoll
{
    internal const string Tag = "rate-feed-poll";

    // EF writes a query tag as the command's first line, a SQL comment.
    private const string Comment = "-- " + Tag;

    /// <summary>Whether <paramref name="command"/> is the rate feed's poll — for the SqlClient tracing filter.</summary>
    public static bool Owns(object? command) => command is DbCommand { CommandText: var text } && IsPoll(text);

    /// <summary>Whether <paramref name="sql"/> is the rate feed's poll — for a logged command's text.</summary>
    /// <remarks>
    /// The first line, and all of it: only that line is read, and a tag that merely begins with this one
    /// (<c>rate-feed-poll-history</c>) is not it.
    /// </remarks>
    public static bool IsPoll(string? sql) =>
        sql is not null
        && sql.StartsWith(Comment, StringComparison.Ordinal)
        && sql.Length > Comment.Length
        && sql[Comment.Length] is '\r' or '\n';
}
