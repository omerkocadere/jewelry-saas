using System.Text.RegularExpressions;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Architecture;

/// <summary>
/// Whose rows production code reads is said in one place each: the data scope a unit of work runs in, and
/// <c>AcrossShops()</c> for the one read that crosses shops. These tests read the sources, so a new way round either
/// fails the build rather than a review.
/// </summary>
/// <remarks>
/// Comments are left out of every scan — a remark may name what the code must not do. Generated output under
/// <c>bin</c> and <c>obj</c> is not source.
/// </remarks>
public partial class TenancyArchitectureTests
{
    private static readonly string[] ProductionProjects = ["Application", "Infrastructure", "Api"];

    /// <summary>
    /// An unnamed <c>IgnoreQueryFilters()</c> lifts the tenant filter and soft delete together, so a read that wanted
    /// one of them gets both. A read across shops is <c>AcrossShops()</c>; one that wants deleted rows is
    /// <c>WithDeleted()</c>.
    /// </summary>
    [Fact]
    public void Production_code_has_no_unnamed_IgnoreQueryFilters()
    {
        var offenders = Occurrences(UnnamedIgnore()).ToList();

        Assert.True(offenders.Count == 0, Describe("an unnamed IgnoreQueryFilters()", offenders));
    }

    /// <summary>
    /// The tenant filter is lifted by name in <c>AcrossShops()</c> alone, which refuses every scope but the platform's.
    /// A lift anywhere else would read across shops from a shop's own request.
    /// </summary>
    [Fact]
    public void No_named_tenant_lift_outside_AcrossShops()
    {
        var offenders = Occurrences(TenantFilterName())
            .Where(found => !TenantFilterHomes.Contains(found.File, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Assert.True(offenders.Count == 0, Describe("the tenant filter named", offenders));
    }

    /// <summary>
    /// A platform scope reads every shop. Opened from a shop's own request it would hand that request the platform's
    /// reach, so the platform lookups a shop request may make go through <c>IdentityDirectory</c> (spec §8.6), and
    /// every other file that opens one is work no shop's request runs: a job, a sweep, the seeder, a SuperAdmin's own
    /// cookie.
    /// </summary>
    /// <remarks>
    /// The list is exact both ways: a file that stops opening one leaves it, so the list never vouches for code that is
    /// gone.
    /// </remarks>
    [Fact]
    public void Only_IdentityDirectory_opens_a_platform_scope_from_a_shop_request()
    {
        var opening = Occurrences(OpensPlatformScope()).Select(found => found.File).ToHashSet();

        Assert.Equal(PlatformScopeOpeners.Keys.Order(StringComparer.Ordinal), opening.Order(StringComparer.Ordinal));
    }

    /// <summary>The files that may open a platform scope, each with why it is no shop's request.</summary>
    private static readonly Dictionary<string, string> PlatformScopeOpeners = new()
    {
        ["Application/Common/Interfaces/Tenancy/IDataScopeRunner.cs"] = "Declares it.",
        ["Infrastructure/Tenancy/DataScopeRunner.cs"] = "Defines it.",
        ["Infrastructure/Identity/IdentityDirectory.cs"] =
            "The named platform lookups a shop request may make (spec §8.6): the e-mail check, the impersonator.",
        ["Infrastructure/Identity/SessionVersionStampValidator.cs"] =
            "Re-checks a SuperAdmin's own cookie, a principal with no shop; a shop user's is re-checked in its shop.",
        ["Infrastructure/Data/Seeders/DatabaseSeeder.cs"] = "Seeds at startup, before any request.",
        ["Infrastructure/Services/Background/AiStudioRenderJob.cs"] =
            "Hangfire: reads the render's shop off its row, then runs the render in that shop.",
        ["Infrastructure/Services/Background/AiStudioJobSweeper.cs"] =
            "Background service: re-delivers every shop's stranded renders.",
        ["Infrastructure/Services/Background/CreditExpirySweeper.cs"] =
            "Hangfire: expires every shop's lapsed credit lots.",
        ["Infrastructure/Services/Background/FreezeListRefreshJob.cs"] =
            "Hangfire: refreshes the platform's list, then rescans each shop's open accounts in that shop.",
        ["Infrastructure/Services/Background/InvoiceAutoIssueJob.cs"] =
            "Hangfire dispatcher: lists the shops with invoicing work; each turn runs in its shop.",
        ["Infrastructure/Services/Background/OrderTrackingSyncJob.cs"] =
            "Hangfire dispatcher: lists the shops whose orders it syncs; each turn runs in its shop.",
        ["Infrastructure/Services/Background/QrScanAutoCancelService.cs"] =
            "Background service: cancels every shop's stale QR scans.",
        ["Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs"] =
            "Background service: watches the platform's rate feed.",
        ["Infrastructure/Services/ExchangeRates/DevExchangeRateFeedService.cs"] =
            "Background service, Development only: feeds the platform's rates.",
        ["Infrastructure/Services/Telemetry/BusinessMetricsService.cs"] =
            "Background service: counts across every shop.",
    };

    /// <summary>Where the tenant filter's name belongs: where it is declared, built, and lifted.</summary>
    private static readonly string[] TenantFilterHomes =
    [
        "Application/Common/QueryFilters.cs",
        "Application/Common/Extensions/TenancyQueryExtensions.cs",
        "Infrastructure/Data/ModelConfiguration/QueryFilterConventions.cs",
    ];

    /// <summary>Every place outside comments where <paramref name="pattern"/> matches production code.</summary>
    private static IEnumerable<(string File, int Line)> Occurrences(Regex pattern)
    {
        var backend = Path.Combine(RepositoryRoot.Path, "src", "backend");
        foreach (var project in ProductionProjects)
        {
            foreach (
                var path in Directory.EnumerateFiles(
                    Path.Combine(backend, project),
                    "*.cs",
                    SearchOption.AllDirectories
                )
            )
            {
                var file = Path.GetRelativePath(backend, path).Replace('\\', '/');
                if (file.Split('/').Any(segment => segment is "bin" or "obj"))
                    continue;

                var lines = CodeOf(File.ReadAllText(path));
                for (var i = 0; i < lines.Length; i++)
                    if (pattern.IsMatch(lines[i]))
                        yield return (file, i + 1);
            }
        }
    }

    /// <summary>The source's lines with its comments blanked: block comments, then whatever follows
    /// <c>//</c>.</summary>
    /// <remarks>Block comments keep their line breaks, so a line number still points at the source's own
    /// line.</remarks>
    private static string[] CodeOf(string source)
    {
        var withoutBlocks = BlockComment()
            .Replace(source, block => new string('\n', block.Value.Count(c => c == '\n')));
        return
        [
            .. withoutBlocks
                .Split('\n')
                .Select(line => line.IndexOf("//", StringComparison.Ordinal) is var at and >= 0 ? line[..at] : line),
        ];
    }

    private static string Describe(string what, IReadOnlyCollection<(string File, int Line)> offenders) =>
        $"Production code with {what}:\n" + string.Join("\n", offenders.Select(o => $"  {o.File}:{o.Line}"));

    [GeneratedRegex(@"\bIgnoreQueryFilters\s*\(\s*\)")]
    private static partial Regex UnnamedIgnore();

    [GeneratedRegex(@"\bQueryFilters\.Tenant\b|""TenantFilter""")]
    private static partial Regex TenantFilterName();

    [GeneratedRegex(@"\bInPlatformAsync\b")]
    private static partial Regex OpensPlatformScope();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex BlockComment();
}
