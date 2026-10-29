using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

internal static class TrackedOrderLineValues
{
    /// <summary>The values a piece holds in one column, in their order: a necklace's two charms, first then second.</summary>
    public static IEnumerable<string> ValuesOf(this TrackedOrderLine line, LineField field) =>
        line.ChoicesInOrder().Where(c => c.Field == field).Select(c => c.Value);
}
