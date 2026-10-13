using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>The identification stamp of a fiş that never came near the threshold: what a test that is not about
/// identification hands to <c>SaleDocument.Complete</c>.</summary>
internal static class IdentificationStamps
{
    public static readonly IdentificationStamp Small = new(0m, TransactionSide.Gave, 370_000m, null, null);
}
