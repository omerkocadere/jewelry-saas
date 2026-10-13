using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>Where the freeze list comes from and how fresh a screening's copy must be.</summary>
public sealed class FreezeListOptions
{
    public const string SectionName = "FreezeList";

    /// <summary>MASAK's own search endpoint — the one its "Kişi Arama" form calls. Not a documented API: it may change.</summary>
    [Required, Url]
    public string Endpoint { get; init; } = "https://masak.hmb.gov.tr/portal/v2/masak/mvd/malvarligi-dondurulanlar";

    /// <summary>How long a sale waits for MASAK before screening against the copy it has. Measured 0,3 s on 2026-09-26.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:00:30")]
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>A sale asks MASAK only if nobody has in this long — also what keeps a busy counter from hammering it
    /// (back-to-back requests were seen to drop the connection).</summary>
    /// <remarks>Ten minutes (owner's decision, 14.10.2026; it was one): the list changes once or twice a month, and the
    /// ask is made inside the sale that finds the copy old — at one minute a busy platform asked up to 1.440 times a day,
    /// each time with a customer waiting.</remarks>
    [Range(typeof(TimeSpan), "00:00:00", "01:00:00")]
    public TimeSpan FreshFor { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Failed asks in a row after which the platform's alert is logged at Error.</summary>
    [Range(1, 100)]
    public int FailuresBeforeAlert { get; init; } = 3;

    /// <summary>A new list shorter than this share of the last one is refused as broken, and the old one kept.</summary>
    [Range(0.1, 1.0)]
    public double MinimumKeptShare { get; init; } = 0.8;
}
