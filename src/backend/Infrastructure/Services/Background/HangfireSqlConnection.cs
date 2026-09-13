using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Hangfire opens its SQL connections under its own Application Name, so its storage traffic — the
/// 200 ms queue poll, distributed locks, expiration sweeps — is identifiable by who sent it: in
/// <c>sys.dm_exec_sessions.program_name</c> on the server, and in the SqlClient tracing filter that keeps
/// it out of Grafana. Tagging and recognising live together here so the two can never drift apart.
/// </summary>
public static class HangfireSqlConnection
{
    private const string ApplicationName = "KuyumSmart.Hangfire";

    // Serialised by the builder itself, so the match follows whatever spelling SqlClient writes back.
    private static readonly string ApplicationNameSegment =
        new SqlConnectionStringBuilder { ApplicationName = ApplicationName }.ConnectionString;

    /// <summary>The app's connection string, pointed at the same database, under Hangfire's name.</summary>
    internal static string? Tag(string? connectionString) =>
        connectionString is null
            ? null
            : new SqlConnectionStringBuilder(connectionString) { ApplicationName = ApplicationName }.ConnectionString;

    /// <summary>Whether <paramref name="command"/> runs on a connection Hangfire opened.</summary>
    public static bool Owns(object? command) =>
        command is DbCommand { Connection.ConnectionString: string connectionString }
        && connectionString.Contains(ApplicationNameSegment, StringComparison.Ordinal);
}
