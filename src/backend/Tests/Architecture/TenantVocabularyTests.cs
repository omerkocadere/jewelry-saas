using System.Text.RegularExpressions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace KuyumSmart.Tests.Architecture;

/// <summary>
/// The jeweller's business has one name in code, <c>Tenant</c>; its branch is a <c>Store</c>. No name in the backend
/// says "shop", so nobody reading <c>shopId</c> beside <c>StoreId</c> has to wonder whether the two were confused.
/// </summary>
/// <remarks>
/// <para><b>Names, not words.</b> The sources are read as C# syntax trees and only identifiers count — a type, a
/// member, a local, a parameter, a test's name. A comment, a string, an XML doc or a disabled <c>#if</c> branch is not a
/// name. Prose is kept in the same vocabulary by review, not by this test.</para>
///
/// <para><b>What may still say "shop"</b> is what never meant the tenant: ikas's own storefront (<c>IkasShop…</c>, a
/// <c>WebShop</c>), a <c>Workshop</c> card (atölye) and "shopping". Every "shop" in a name has to sit inside one of
/// those words for the name to pass.</para>
///
/// <para>The EF migrations are history and the PayFlex client is generated (<c>dotnet-svcutil</c>): neither is read.</para>
/// </remarks>
public class TenantVocabularyTests
{
    [Fact]
    public void The_backend_has_one_name_for_the_tenant()
    {
        var sources = Sources();
        Assert.NotEmpty(sources);

        var offenders = sources.SelectMany(source => Misnamed(source.File, source.Text)).ToList();

        Assert.True(
            offenders.Count == 0,
            "Names that call the tenant a shop (the tenant is Tenant, its branch is Store):\n"
                + string.Join("\n", offenders.Select(o => $"  {o.File}:{o.Line}  {o.Name}"))
        );
    }

    /// <summary>The guard flags names and nothing else, and lets ikas's web shop, a workshop and shopping through.</summary>
    [Fact]
    public void The_guard_reads_names_not_words()
    {
        const string sample = """
            // A shop in a comment is prose.
            class AShop                                         // line 2
            {
                IIkasShopReader ikasShop;                       // ikas's storefront
                int WorkshopId;
                string ShoppingList = "the shop's list";        // a string is no name
                void Sync(int shopId, Tenant tenant)            // line 7
                {
                    var webShopStatus = 1;
                    var SHOP_TIME_ZONE = "Europe/Istanbul";      // line 10
                    var workshopShop = 2;                       // line 11: the second "shop" is the tenant's
                }
            }
            """;

        var found = Misnamed("Sample.cs", sample).ToList();

        Assert.Equal(
            [(2, "AShop"), (7, "shopId"), (10, "SHOP_TIME_ZONE"), (11, "workshopShop")],
            found.Select(o => (o.Line, o.Name))
        );
    }

    /// <summary>"shop" inside a word that never meant the tenant.</summary>
    /// <remarks>Culture-invariant: under tr-TR a case-blind "ikas" does not match "Ikas" (I lowers to ı).</remarks>
    private static readonly Regex NotTheTenant = new(
        "ikasshop|webshop|workshop|shopping",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    private static readonly Regex TheWord = new("shop", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Every identifier in <paramref name="source"/> with a "shop" outside the words it may sit in.</summary>
    private static IEnumerable<(string File, int Line, string Name)> Misnamed(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        return tree.GetRoot()
            .DescendantTokens()
            .Where(token => token.IsKind(SyntaxKind.IdentifierToken) && MisnamesTheTenant(token.ValueText))
            .Select(token => (file, tree.GetLineSpan(token.Span).StartLinePosition.Line + 1, token.ValueText));
    }

    private static bool MisnamesTheTenant(string name) => TheWord.IsMatch(NotTheTenant.Replace(name, ""));

    /// <summary>Every backend source but the migrations and the generated PayFlex client, by its path under <c>src/backend</c>.</summary>
    private static List<(string File, string Text)> Sources()
    {
        var backend = Path.Combine(RepositoryRoot.Path, "src", "backend");
        return
        [
            .. Directory
                .EnumerateFiles(backend, "*.cs", SearchOption.AllDirectories)
                .Select(path => (File: Path.GetRelativePath(backend, path).Replace('\\', '/'), Path: path))
                .Where(source => !source.File.Split('/').Any(segment => segment is "bin" or "obj"))
                .Where(source => !source.File.StartsWith("Infrastructure/Data/Migrations/", StringComparison.Ordinal))
                .Where(source => !source.File.EndsWith("/Generated/Reference.cs", StringComparison.Ordinal))
                .Select(source => (source.File, File.ReadAllText(source.Path))),
        ];
    }
}
