using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.Identification;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>The identification gate as the handlers of a fiş and of a hand-posted entry are built with it in a test.</summary>
internal static class IdentificationGates
{
    /// <summary>The default threshold (370.000 TL) and lookback, read against <paramref name="db"/> at <paramref name="clock"/>.</summary>
    public static IdentificationGate For(IApplicationDbContext db, TimeProvider clock) =>
        new(db, clock, Options.Create(new IdentificationOptions()));
}
