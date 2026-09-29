using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A rate sheet as one request sees it: its own cache unless a test shares one on purpose.</summary>
internal static class RateSheets
{
    public static TenantRateSheet Fresh(
        IApplicationDbContext db,
        ICurrentUser user,
        TimeProvider? time = null,
        ICacheService? cache = null,
        TenantRatesVersion? versions = null
    ) =>
        new(db, user, time ?? TimeProvider.System, cache ?? new RecordingCache(), versions ?? new TenantRatesVersion());
}
