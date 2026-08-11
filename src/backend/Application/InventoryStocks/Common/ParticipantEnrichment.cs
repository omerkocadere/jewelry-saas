using KuyumSmart.Application.Common.UserNames;

namespace KuyumSmart.Application.InventoryStocks.Common;

internal static class ParticipantEnrichment
{
    /// <summary>
    /// Fills participant display names from a pre-fetched lookup.
    /// </summary>
    /// <remarks>
    /// Four queries project this list — the scan list, the scan report, the live QR state and the
    /// scan product list — and all four used to resolve the name in SQL through the participant's
    /// user navigation. That navigation carries the soft-delete filter, so one departure blanked the
    /// name in all four places at once. Resolving here keeps the fix in one place.
    /// </remarks>
    internal static List<ParticipantSummaryDto> WithNames(
        this IReadOnlyCollection<ParticipantSummaryDto> participants,
        UserNameLookup names
    ) => [.. participants.Select(p => p with { User = names.Get(p.UserId) })];
}
