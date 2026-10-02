using System.Globalization;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Infrastructure.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The shipped translations as the running API reads them — the registration the app makes, over the real
/// <c>AppTranslations.{lang}.json</c> — by the request's culture, then its parents.
/// </summary>
public class AppTranslationsTests
{
    private sealed class ApiHost(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "KuyumSmart.Api";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(root);
    }

    private static readonly string ApiRoot = FindApiRoot();

    private static string FindApiRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend", "Api")))
            dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("No repository root."), "src", "backend", "Api");
    }

    /// <summary>A fresh process's localization: nothing read by any request yet.</summary>
    private static ServiceProvider Fresh()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ApiHost(ApiRoot));
        services.AddLocalizationServices();
        return services.BuildServiceProvider();
    }

    private static T In<T>(string culture, Func<T> read)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            return read();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task TheFirstRequestsInALanguage_AllAtOnce_LeaveEveryKeyTranslated()
    {
        // What a page opening fires: several requests in one language at the same moment, each building a validator
        // that reads its fields' names. None may come back with a key, nor leave one behind for the requests after.
        for (var process = 0; process < 10; process++)
        {
            await using var provider = Fresh();
            var localizer = provider.GetRequiredService<ILocalizer>();

            using var go = new ManualResetEventSlim();
            var requests = Enumerable
                .Range(0, 16)
                .Select(_ => Task.Factory.StartNew(
                    () =>
                    {
                        go.Wait();
                        return In("tr-TR", () => localizer["PropertyName.To"]);
                    },
                    TaskCreationOptions.LongRunning
                ))
                .ToArray();
            go.Set();

            Assert.All(await Task.WhenAll(requests), name => Assert.Equal("Bitiş tarihi", name));
            Assert.Equal("Bitiş tarihi", In("tr-TR", () => localizer["PropertyName.To"]));
        }
    }

    [Theory]
    [InlineData("tr-TR", "Bitiş tarihi")]
    [InlineData("de-DE", "Enddatum")]
    [InlineData("en-US", "End date")]
    public void ARegionalCulture_ReadsItsLanguage(string culture, string expected)
    {
        using var provider = Fresh();

        Assert.Equal(expected, In(culture, () => provider.GetRequiredService<ILocalizer>()["PropertyName.To"]));
    }

    [Fact]
    public void ALanguageNotShipped_GetsTheKeyBack_MarkedNotFound()
    {
        using var provider = Fresh();
        var strings = provider.GetRequiredService<IStringLocalizer<AppTranslations>>();

        var found = In("fr-FR", () => strings["PropertyName.To"]);

        Assert.True(found.ResourceNotFound);
        Assert.Equal("PropertyName.To", found.Value);
        Assert.True(In(CultureInfo.InvariantCulture.Name, () => strings["PropertyName.To"]).ResourceNotFound);
    }

    [Fact]
    public void ArgumentsAreWrittenIntoTheTranslation()
    {
        using var provider = Fresh();
        var strings = provider.GetRequiredService<IStringLocalizer<AppTranslations>>();

        Assert.Equal("Şifre en az 8 karakter olmalıdır.", In("tr-TR", () => strings["Identity.PasswordTooShort", 8].Value));
    }
}
