using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Valuables.Common;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A rate sheet as one request sees it — in the data scope of <c>db</c>, as the app's is — with its own cache unless a
/// test shares one on purpose.
/// </summary>
internal static class RateSheets
{
    public static TenantRateSheet Fresh(
        IApplicationDbContext db,
        TimeProvider? time = null,
        ICacheService? cache = null,
        TenantRatesVersion? versions = null
    ) => new(db, time ?? TimeProvider.System, cache ?? new RecordingCache(), versions ?? new TenantRatesVersion());
}
