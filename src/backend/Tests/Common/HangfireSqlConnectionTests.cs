using KuyumSmart.Infrastructure.Services.Background;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// Hangfire polls its queue every 200 ms, so its SQL is ~99% of every command the app runs. It opens its
/// connections under its own Application Name so the tracing filter can drop that traffic by who sent it —
/// never by guessing at SQL text — while every query the app itself runs keeps being traced.
/// </summary>
public class HangfireSqlConnectionTests
{
    private const string AppConnectionString = "Data Source=db.example;Initial Catalog=KuyumSmart;Integrated Security=True";

    private static SqlCommand CommandOn(string? connectionString) =>
        new("SELECT 1", connectionString is null ? null : new SqlConnection(connectionString));

    [Fact]
    public void A_command_on_a_Hangfire_connection_is_Hangfires()
    {
        var command = CommandOn(HangfireSqlConnection.Tag(AppConnectionString));

        Assert.True(HangfireSqlConnection.Owns(command));
    }

    [Fact]
    public void A_command_on_the_apps_own_connection_is_not_Hangfires()
    {
        var command = CommandOn(AppConnectionString);

        Assert.False(HangfireSqlConnection.Owns(command));
    }

    [Fact]
    public void An_app_connection_that_names_itself_is_still_not_Hangfires()
    {
        var command = CommandOn(AppConnectionString + ";Application Name=KuyumSmart.Api");

        Assert.False(HangfireSqlConnection.Owns(command));
    }

    [Fact]
    public void Tagging_replaces_an_existing_application_name()
    {
        var command = CommandOn(HangfireSqlConnection.Tag(AppConnectionString + ";Application Name=KuyumSmart.Api"));

        Assert.True(HangfireSqlConnection.Owns(command));
    }

    [Fact]
    public void Tagging_keeps_Hangfire_on_the_same_server_and_database()
    {
        var tagged = new SqlConnectionStringBuilder(HangfireSqlConnection.Tag(AppConnectionString));
        var original = new SqlConnectionStringBuilder(AppConnectionString);

        Assert.Equal(original.DataSource, tagged.DataSource);
        Assert.Equal(original.InitialCatalog, tagged.InitialCatalog);
        Assert.Equal(original.IntegratedSecurity, tagged.IntegratedSecurity);
    }

    [Fact]
    public void A_missing_connection_string_stays_missing()
    {
        Assert.Null(HangfireSqlConnection.Tag(null));
    }

    [Fact]
    public void A_command_without_a_connection_is_not_Hangfires()
    {
        Assert.False(HangfireSqlConnection.Owns(CommandOn(null)));
    }

    [Fact]
    public void Something_that_is_not_a_command_is_not_Hangfires()
    {
        Assert.False(HangfireSqlConnection.Owns(new object()));
    }
}
