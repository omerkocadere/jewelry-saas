using System.Text.RegularExpressions;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Every read that returns a <i>set</i> of vaults says which kinds it serves.
/// </summary>
/// <remarks>
/// <para><b>A bank account is a <c>Vault</c> in the model and is not a kasa at the counter.</b> The
/// first half is load-bearing — it is what gives card and havale money a balance and a history at all.
/// The second half is what a jeweler sees: a çekmece is opened and counted, an account is read off a
/// statement, and no screen should offer one where the other belongs.</para>
///
/// <para><b>That split used to live nowhere.</b> It was remembered at each call site, and forgotten at
/// three: <c>GetVaults</c> listed accounts on the drawer-management screen, whose edit form then asked
/// a bank account which branch it stands in; <c>GetVaultOptions</c> was titled "every open drawer"
/// while returning accounts too; and the cari dialog sorted the two apart in the browser. Nothing
/// failed loudly in any of them.</para>
///
/// <para>So the rule is written down and checked here rather than reviewed. <c>.Drawers()</c>,
/// <c>.BankAccounts()</c> and <c>.OfAnyKind()</c> are the three ways to say it, and the third filters
/// nothing at all — it exists so that "I meant both" is a sentence somebody typed rather than what
/// happens when they type nothing.</para>
///
/// <para><b>Naming one vault by id is exempt</b>, and only that: a read asking for <i>that</i> vault
/// has no kind to be wrong about. Adding a row is exempt too — a factory already decided the kind.</para>
/// </remarks>
public class VaultKindSeamTests
{
    /// <summary>The three ways a set-returning read declares its kinds.</summary>
    private static readonly string[] Declarations = ["Drawers()", "BankAccounts()", "OfAnyKind()"];

    /// <summary>Writes, which carry their kind in the factory that built the row.</summary>
    private static readonly string[] Writes =
    [
        ".Vaults.Add(",
        ".Vaults.AddRange(",
        ".Vaults.Remove(",
        ".Vaults.RemoveRange(",
        ".Vaults.Update(",
    ];

    [Fact]
    public void EveryVaultSetRead_SaysWhichKindsItServes()
    {
        var offenders = ApplicationSources()
            .SelectMany(file => VaultReadsIn(file.Path, file.Text))
            .Where(read => !read.IsExempt && !Declarations.Any(read.Statement.Contains))
            .Select(read => $"{read.Path}:{read.Line}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These reads return a set of vaults without saying which kinds they serve. Chain "
                + ".Drawers(), .BankAccounts() or .OfAnyKind() — the last one filters nothing and is "
                + "how you say you meant both:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, offenders)
        );
    }

    /// <summary>
    /// "May this vault hold this?" is asked by the single writer, and by the transfer that can see
    /// both ends — nowhere else.
    /// </summary>
    /// <remarks>
    /// <para>It used to be asked at each posting path, and it was written at two of the six. The four
    /// that forgot accepted 22-ayar hurda into a Garanti account, and <c>VaultBalance</c> keeps a row
    /// for every valuable a vault has ever held, so the mistake outlived its own correction.</para>
    ///
    /// <para><c>CreateVaultTransferCommand</c> is the one exemption and is not a copy: it asks about
    /// the <i>far</i> end of a transfer, which the writer never sees, and it asks before the transfer
    /// is created rather than when it is accepted — so the seller is refused at the screen they are
    /// standing at.</para>
    /// </remarks>
    [Fact]
    public void TheVaultKindRule_IsAskedByTheWriterAndNotCopiedToCallers()
    {
        string[] permitted = ["VaultPosting.cs", "CreateVaultTransferCommand.cs"];

        var offenders = ApplicationSources()
            .Where(file => file.Text.Contains(".Holds("))
            .Select(file => Path.GetFileName(file.Path))
            .Where(name => !permitted.Contains(name))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "Vault.Holds is asked by VaultPosting, the single writer, so a new posting path inherits "
                + "it without anyone deciding to. These ask it themselves instead:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, offenders)
        );

        var writer = ApplicationSources().Single(file => Path.GetFileName(file.Path) == "VaultPosting.cs");

        Assert.Contains(".Holds(asset)", writer.Text);
    }

    /// <summary>
    /// <c>OfAnyKind</c> earns its place only by being a no-op — a filter there would make every caller
    /// that meant "both" quietly wrong, which is the failure this whole seam exists to prevent.
    /// </summary>
    [Fact]
    public void OfAnyKind_FiltersNothing()
    {
        var vaults = new[]
        {
            Vault.OpenDrawer("Ön Kasa", storeId: 1),
            Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY),
        }.AsQueryable();

        Assert.Equal(2, vaults.OfAnyKind().Count());
        Assert.Equal(VaultKind.Drawer, Assert.Single(vaults.Drawers()).Kind);
        Assert.Equal(VaultKind.Bank, Assert.Single(vaults.BankAccounts()).Kind);
    }

    // ── Reading the sources ───────────────────────────────────────────────────

    private sealed record VaultRead(string Path, int Line, string Statement, bool IsExempt);

    /// <summary>
    /// Every <c>.Vaults</c> in a file, with the statement it opens — from the occurrence to the first
    /// <c>;</c>, which is where a LINQ chain ends whatever line it wraps onto.
    /// </summary>
    private static IEnumerable<VaultRead> VaultReadsIn(string path, string text)
    {
        // The DbSet, not the namespace: `using KuyumSmart.Domain.Vaults;` and
        // `Application.Vaults.Common` appear in nearly every file this walks.
        foreach (Match match in Regex.Matches(text, @"[Cc]ontext\s*(\.Vaults\b)"))
        {
            var set = match.Groups[1].Index;
            var end = text.IndexOf(';', set);
            var statement = end == -1 ? text[set..] : text[set..end];

            // `v.Id == x` names one vault. Spelled against the lambda's own parameter, not any `.Id`:
            // `request.Id == null` sits inside a name check that spans every vault, and matching it
            // let that read through unexamined — the exact silence this test exists to break.
            //
            // `v.Id != x` is not an exemption either. That is the tenant-wide name check, which spans
            // both kinds deliberately and has to say so.
            var namesOne = statement.Contains("v.Id ==", StringComparison.Ordinal);
            var writes = Writes.Any(w => statement.StartsWith(w, StringComparison.Ordinal));

            yield return new VaultRead(
                Path.GetFileName(path),
                text[..set].Count(c => c == '\n') + 1,
                statement,
                namesOne || writes
            );
        }
    }

    private static IEnumerable<(string Path, string Text)> ApplicationSources() =>
        Directory
            .EnumerateFiles(ApplicationRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(path => (path, File.ReadAllText(path)));

    /// <summary>Walks up to the repo root, the way <c>TranslationFiles</c> does.</summary>
    private static string ApplicationRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "backend", "Api")))
                dir = dir.Parent;

            return dir is null
                ? throw new DirectoryNotFoundException("Could not locate the repository root.")
                : Path.Combine(dir.FullName, "src", "backend", "Application");
        }
    }
}
