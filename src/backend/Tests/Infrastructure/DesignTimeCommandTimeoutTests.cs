using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Tests.Infrastructure;

/// <summary>
/// <c>EF.IsDesignTime</c> is one static flag for the whole process; the tests that set it run alone, so no other test
/// builds a context while it is up.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DesignTimeCollection
{
    public const string Name = "design-time";

    private DesignTimeCollection() { }
}

/// <summary>
/// <c>dotnet ef database update</c> applies a migration under app_offline, where a large backfill must not be cut at
/// the request default; the app itself keeps that default.
/// </summary>
[Collection(DesignTimeCollection.Name)]
public class DesignTimeCommandTimeoutTests
{
    [Fact]
    public void The_design_time_tools_wait_ten_minutes_for_a_command() =>
        Assert.Equal(DatabaseServiceExtensions.DesignTimeCommandTimeoutSeconds, CommandTimeoutWhen(designTime: true));

    [Fact]
    public void The_app_keeps_the_default_command_timeout() => Assert.Null(CommandTimeoutWhen(designTime: false));

    /// <summary>
    /// The command timeout the app's own registration gives its context, with the tools' flag as given.
    /// </summary>
    private static int? CommandTimeoutWhen(bool designTime)
    {
        var was = EF.IsDesignTime;
        EF.IsDesignTime = designTime;
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:TestConnection"] = "Server=(local);Database=none;Trusted_Connection=True",
                    }
                )
                .Build();
            using var services = new ServiceCollection()
                .AddDataScope()
                .AddSingleton(TimeProvider.System)
                .AddSingleton<ICurrentUser>(new FakeCurrentUser())
                .AddSingleton<IOrderChangeBus, OrderChangeBus>()
                .AddDatabase(configuration, new Host(Environments.Development))
                .BuildServiceProvider();
            using var scope = services.CreateScope();

            return RelationalOptionsExtension
                .Extract(scope.ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>())
                .CommandTimeout;
        }
        finally
        {
            EF.IsDesignTime = was;
        }
    }

    private sealed class Host(string environment) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environment;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
