using KuyumSmart.Application.CurrentAccounts.GetEntries;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// The index a fiş cancellation finds its ledger entries through.
/// </summary>
/// <remarks>
/// Led by the source, not by the tenant. Measured on 60,000 entries when the tenant filter compiled to
/// <c>(@p = 1 OR TenantId = @t)</c>, <c>(TenantId, SourceKind, SourceId)</c> was a scan of the whole index (206
/// logical reads) and <c>(SourceKind, SourceId)</c> a seek (5). The filter is one equality now; a fiş's source names
/// one tenant's entries, so the source alone still seeks, and the shape stays pinned. The keys to the account and to
/// the identification lead with the tenant — the pair — and are not this index.
/// </remarks>
public class CurrentAccountEntryIndexTests
{
    [Fact]
    public void AFisEntries_AreFoundBySource()
    {
        using var context = ModelOnlyContext.Create();

        var indexes = context.Model.FindEntityType(typeof(CurrentAccountEntry))!.GetIndexes().ToList();

        var bySource = Assert.Single(
            indexes,
            i => i.Properties.Select(p => p.Name).SequenceEqual(["SourceKind", "SourceId"])
        );
        Assert.Equal("[SourceId] IS NOT NULL", bySource.GetFilter());

        Assert.DoesNotContain(
            indexes,
            i => i.Properties[0].Name == "TenantId" && i.Properties.Any(p => p.Name == "SourceId")
        );
    }

    /// <summary>
    /// "Was anything ever settled through this drawer?" is asked before a drawer is deleted and of every row
    /// of the vault list (<c>VaultHistory</c>). Sought by the drawer alone, over the entries that name one:
    /// a correction or an opening balance moves through no drawer, and is not in the index.
    /// </summary>
    [Fact]
    public void ADrawersEntries_AreFoundByTheDrawer()
    {
        using var context = ModelOnlyContext.Create();

        var indexes = context.Model.FindEntityType(typeof(CurrentAccountEntry))!.GetIndexes();

        var byDrawer = Assert.Single(indexes, i => i.Properties.Select(p => p.Name).SequenceEqual(["VaultId"]));
        Assert.Equal("[VaultId] IS NOT NULL", byDrawer.GetFilter());
    }

    /// <summary>
    /// The ledger's "bakiye" is counted back from the balance the account holds: one statement, the balance
    /// row less the entries written after the page's newest line as one sum. The entries up to that line —
    /// the whole history, on the first page — are never read.
    /// </summary>
    [Fact]
    public void TheBalanceAfterAMovement_IsTheBalanceRow_LessWhatWasWrittenSince_InOneStatement()
    {
        using var context = ModelOnlyContext.Create();
        var at = new DateTimeOffset(2026, 10, 8, 9, 0, 0, TimeSpan.Zero);

        var sql = GetCurrentAccountEntriesQueryHandler
            .BalanceAfter(context, accountId: 5, SettlementUnit.TRY, at, entryId: 9)
            .ToQueryString();

        Assert.Matches(@"SELECT \[\w+\]\.\[Balance\] - \(\s*SELECT COALESCE\(SUM\(\[\w+\]\.\[Amount\]\), 0\.0\)", sql);
        Assert.Matches(@"FROM \[CurrentAccountBalances\]", sql);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(sql, @"FROM \[CurrentAccountEntries\]"));

        // After the line, in the order the ledger is read: a later instant, or the same one and a later id.
        Assert.Matches(@"\[OccurredAt\] > @occurredAt", sql);
        Assert.Matches(@"\[OccurredAt\] = @occurredAt AND \[\w+\]\.\[Id\] > @entryId", sql);
    }
}
