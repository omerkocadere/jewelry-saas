using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// The index a fiş cancellation finds its ledger entries through.
/// </summary>
/// <remarks>
/// Led by the source, never by the tenant. The tenant filter compiles to <c>(@p = 1 OR TenantId = @t)</c>
/// — it also admits a SuperAdmin — so SQL Server never seeks a leading <c>TenantId</c>. Measured on 60,000
/// entries, <c>(TenantId, SourceKind, SourceId)</c> was a scan of the whole index (206 logical reads) and
/// <c>(SourceKind, SourceId)</c> a seek (5). The answer is the same either way, which is why the shape is
/// pinned here.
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

        Assert.DoesNotContain(indexes, i => i.Properties[0].Name == "TenantId" && i.Properties.Count > 1);
    }
}
