using KuyumSmart.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Tests.Infrastructure;

/// <summary>
/// EF's sensitive-data logging writes every SQL parameter into the log — a customer's TC number, their address, the bytes of a
/// signature. The test site runs as Development, so it is off until someone turns it on, and only there.
/// </summary>
public class SensitiveDataLoggingTests
{
    private sealed class Host(string environment) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environment;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static IConfiguration Config(string? flag) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(
                flag is null ? [] : new Dictionary<string, string?> { ["Database:SensitiveDataLogging"] = flag }
            )
            .Build();

    [Fact]
    public void Development_DoesNotLogParameters_UntilItIsAskedTo() =>
        Assert.False(DatabaseServiceExtensions.LogsSensitiveData(Config(null), new Host(Environments.Development)));

    [Fact]
    public void Development_LogsParameters_WhenAskedTo() =>
        Assert.True(DatabaseServiceExtensions.LogsSensitiveData(Config("true"), new Host(Environments.Development)));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void AnythingButDevelopment_NeverLogsParameters_EvenWhenAsked(string environment) =>
        Assert.False(DatabaseServiceExtensions.LogsSensitiveData(Config("true"), new Host(environment)));
}
