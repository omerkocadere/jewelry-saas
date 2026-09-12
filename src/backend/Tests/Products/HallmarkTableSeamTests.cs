using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The milyem table is physics, and physics may not differ between the client and the server.
/// </summary>
/// <remarks>
/// <para><b>The coefficients are transcribed into TypeScript by hand</b> — `product-helpers.ts` for
/// the hallmarks and their fineness, `valuable.ts` for the two bar subsets — each carrying a
/// "Mirrors X" comment, which is the standard marker for a copy nothing checks. A hallmark added or
/// a coefficient moved on one side and not the other does not fail: it produces a plausible wrong
/// number, on the one class of fact that cannot legitimately disagree.</para>
///
/// <para><b>This branch has already paid for that drift once.</b> <c>Karat24Fineness</c> records it:
/// the bar side moved to 995 on 2026-08-24 while scrap stayed at 999.9, and the split is what made a
/// drawer and the fiş that filled it disagree about the same ten grams.</para>
///
/// <para><b>Why a seam test rather than an endpoint.</b> Serving the table would make the client's
/// copy unnecessary — but <c>KARAT_OPTIONS</c> is a synchronous constant feeding the product form,
/// the POS and the inventory filters, and routing it through <c>LookupData</c> would make every one
/// of those dropdowns briefly empty on a cold load. The labels ("925 (Sterling)") would stay on the
/// client regardless, so the table would still be in two pieces. What was actually wrong is that the
/// numbers were kept in step by review; they are kept in step by this instead, at no runtime cost.
/// The existing guard in <c>product-helpers.spec.ts</c> catches a <i>missing</i> hallmark and never
/// a wrong coefficient — this is the other half.</para>
/// </remarks>
public class HallmarkTableSeamTests
{
    [Fact]
    public void EveryHallmark_CarriesTheSameFinenessOnBothSidesOfTheWire()
    {
        var client = ClientHallmarks();

        var mismatched = Enum.GetValues<Karat>()
            .Select(karat => new
            {
                Karat = karat,
                Wire = WireNameOf(karat),
                Server = karat.GetFineness(),
            })
            .Select(row => new
            {
                row.Karat,
                row.Wire,
                row.Server,
                Client = client.TryGetValue(row.Wire, out var fineness) ? fineness : (decimal?)null,
            })
            .Where(row => row.Client != row.Server)
            .Select(row =>
                $"{row.Karat} (wire '{row.Wire}'): server {row.Server}, client {row.Client?.ToString() ?? "missing"}"
            )
            .ToList();

        Assert.True(
            mismatched.Count == 0,
            "The fineness table in src/angular/src/app/shared/utils/product-helpers.ts disagrees with "
                + "KaratFineness. These are the same physical fact and a difference produces a plausible "
                + "wrong number rather than a failure:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, mismatched)
        );
    }

    [Fact]
    public void TheBarSubsets_AreTheSameOnBothSidesOfTheWire()
    {
        AssertSameSet("GOLD_BAR_KARATS", KaratFineness.GoldBarKarats);
        AssertSameSet("SILVER_BAR_KARATS", KaratFineness.SilverBarKarats);
    }

    private static void AssertSameSet(string clientConstant, IReadOnlySet<Karat> server)
    {
        var expected = server.Select(WireNameOf).OrderBy(name => name, StringComparer.Ordinal).ToList();
        var actual = ClientKaratList(clientConstant).OrderBy(name => name, StringComparer.Ordinal).ToList();

        Assert.True(
            expected.SequenceEqual(actual, StringComparer.Ordinal),
            $"{clientConstant} in src/angular/src/app/shared/valuables/valuable.ts lists "
                + $"[{string.Join(", ", actual)}] where the domain lists [{string.Join(", ", expected)}]. "
                + "A bar has no honest price at a hallmark the market prints no quote for."
        );
    }

    // ── Reading the client's copy ─────────────────────────────────────────────

    /// <summary>The wire spelling — what a <see cref="Karat"/> actually looks like in TypeScript.</summary>
    private static string WireNameOf(Karat karat) =>
        typeof(Karat)
            .GetField(karat.ToString())!
            .GetCustomAttribute<JsonStringEnumMemberNameAttribute>()
            ?.Name ?? karat.ToString();

    /// <summary>Every `{ value: '22K', fineness: 0.916 }` pair the client's table declares.</summary>
    private static Dictionary<string, decimal> ClientHallmarks()
    {
        var source = ReadClientFile("shared", "utils", "product-helpers.ts");

        return Regex
            .Matches(source, @"value:\s*'(?<value>[^']+)',\s*fineness:\s*(?<fineness>[0-9.]+)")
            .ToDictionary(
                match => match.Groups["value"].Value,
                match => decimal.Parse(match.Groups["fineness"].Value, CultureInfo.InvariantCulture),
                StringComparer.Ordinal
            );
    }

    private static List<string> ClientKaratList(string constant)
    {
        var source = ReadClientFile("shared", "valuables", "valuable.ts");
        var declaration = Regex.Match(source, $@"{constant}:\s*readonly Karat\[\]\s*=\s*\[(?<body>[^\]]*)\]");

        Assert.True(declaration.Success, $"Could not find {constant} in valuable.ts — has it been renamed?");

        return [.. Regex.Matches(declaration.Groups["body"].Value, @"'(?<value>[^']+)'").Select(m => m.Groups["value"].Value)];
    }

    /// <summary>Walks up to the repo root, the way <c>TranslationFiles</c> does.</summary>
    private static string ReadClientFile(params string[] segments)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend", "Api")))
            dir = dir.Parent;

        if (dir is null)
            throw new DirectoryNotFoundException("Could not locate the repository root.");

        var path = Path.Combine([dir.FullName, "src", "angular", "src", "app", .. segments]);

        return File.ReadAllText(path);
    }
}
