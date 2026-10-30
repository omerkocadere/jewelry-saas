using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Every value the order sheet prints by name has a word in every language. The localizer answers a missing key with
/// the key itself, so a value added without one prints "Export.OrderTracking.Kind.Repair" into the tenant's Excel — as
/// the repair kind did.
/// </summary>
public class OrderTrackingExportLabelsTests
{
    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryValueTheSheetPrints_HasALabel(string language)
    {
        var translations = TranslationFiles.Load(language);
        static IEnumerable<string> Keys<TEnum>(string column)
            where TEnum : struct, Enum =>
            Enum.GetNames<TEnum>().Select(name => $"Export.OrderTracking.{column}.{name}");

        string[] missing =
        [
            .. Keys<OrderChannel>("Channel")
                .Concat(Keys<OrderKind>("Kind"))
                .Concat(Keys<CatalogFulfilment>("Fulfilment"))
                .Concat(Keys<TrackedOrderStatus>("Status"))
                .Concat(Keys<OrderPaymentMethod>("Payment"))
                .Where(key => !translations.ContainsKey(key)),
        ];

        Assert.Empty(missing);
    }
}
