using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Configuration options for ExchangeRateService validation thresholds.
/// All values are hot-reloaded from appsettings.json at runtime (no restart required) via IOptionsSnapshot.
/// </summary>
/// <remarks>
/// Every property stands on its own, so the <c>[Range]</c> annotations below are the whole of the
/// validation — there is no <c>IValidateOptions</c> implementation and none is missing.
/// </remarks>
public class ExchangeRateOptions
{
    /// <summary>
    /// Configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "ExchangeRate";

    /// <summary>
    /// Maximum allowed deviation from the anomaly baseline (percentage).
    /// A rate deviating more than this from the median of the preceding rows is flagged as Anomalous.
    /// Default: 5%
    /// </summary>
    [Range(1, 100, ErrorMessage = "MaxDeviationPercentage must be between 1 and 100.")]
    public int MaxDeviationPercentage { get; set; } = 5;

    /// <summary>
    /// <b>How old a rate may be and still be charged</b>, in minutes. A provider whose latest row is
    /// older than this is reported as <c>Missing</c> and no price is served from it — the counter
    /// falls back to a typed price. Capped at 43200 (30 days) to prevent <see cref="DateTimeOffset"/>
    /// overflow from values approaching <see cref="int.MaxValue"/>.
    /// Default: 20 minutes. Development sets 14400 so hand-seeded rows stay visible for ten days.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read the name literally before changing it: raising this does not loosen a diagnostic, it
    /// lengthens how long a tenant may sell against a price nobody has refreshed. Providers drop out —
    /// an unanswered call, a zeroed row — and the window covers the short outages without anyone
    /// noticing. Twenty minutes is a deliberate trade: gold rarely moves enough in that time to
    /// matter, and shortening it makes the counter fall back to typed prices during outages a tenant
    /// sees several times a day.
    /// </para>
    /// <para>
    /// <b>Twenty, not fifteen.</b> The window has to outlast the feed's slowest <i>normal</i> cadence.
    /// It was first set against weekend writes fifteen minutes apart (measured 2026-08-29/30), which a
    /// fifteen-minute window lapsed on for seconds before every write. That cadence is gone: a
    /// 2026-09-22 → 29 read found writes about every 30 s even at weekends and no gap over two minutes
    /// inside tenant hours — the longer ones all fall between 23:55 and 04:30, the worst about seventeen
    /// minutes. Twenty stands on its other reason: it rides out an interruption the feed recovers from
    /// on its own, and a real outage still surfaces after twenty.
    /// </para>
    /// <para>
    /// It does <i>not</i> size the anomaly baseline — <see cref="SnapshotRowsPerPair"/> does. The
    /// window only bounds which rows are eligible; the baseline is the newest N-1 of them.
    /// </para>
    /// </remarks>
    [Range(1, 43200, ErrorMessage = "MaxRateAgeMinutes must be between 1 and 43200 (30 days).")]
    public int MaxRateAgeMinutes { get; set; } = 20;

    /// <summary>
    /// Number of most-recent rows per (Provider, CurrencyCode) pair loaded into the request-scoped
    /// snapshot. These rows supply the latest rate and the anomaly-detection baseline (N-1 older rows).
    /// This — not <see cref="MaxRateAgeMinutes"/> — is the knob that sizes the baseline.
    /// Higher values make the baseline harder to move at the cost of more DB rows per request.
    /// Minimum 2: at least one row for the latest rate and one for the baseline.
    /// Default: 10
    /// </summary>
    [Range(2, 100, ErrorMessage = "SnapshotRowsPerPair must be between 2 and 100.")]
    public int SnapshotRowsPerPair { get; set; } = 10;

    /// <summary>
    /// How long the in-process (L1) HybridCache entry for the rate snapshot lives.
    /// All HTTP requests that arrive within this window share one DB query.
    /// The snapshot's key already carries <see cref="RateFeed"/>'s version, so a new row reaches the
    /// next load within about a second regardless of this value — this TTL is the fallback for when
    /// <see cref="RateFeedWatcher"/> is not running.
    /// Default: 5 seconds
    /// </summary>
    [Range(1, 300, ErrorMessage = "SnapshotCacheTtlSeconds must be between 1 and 300.")]
    public int SnapshotCacheTtlSeconds { get; set; } = 5;

    /// <summary>
    /// <b>How long a rate lock holds its copy of the rates</b>, in minutes — how long a basket may be
    /// priced, and its fiş sealed, on the rates it was first priced at.
    /// Default: 10 minutes.
    /// </summary>
    /// <remarks>
    /// <para>Read when a lock is opened. A lock already running keeps the lifetime it was given, so an
    /// edit here reaches the next basket and never one a seller is in the middle of.</para>
    ///
    /// <para><b>It adds to <see cref="MaxRateAgeMinutes"/>, it does not sit inside it.</b> A lock opened
    /// on a reading already nineteen minutes old holds that reading for this long again, so the oldest
    /// rate a fiş can be sealed at is the two added together — thirty minutes at the defaults. Raising
    /// either lengthens that.</para>
    ///
    /// <para>Capped at an hour: past that it is no longer "the rate the customer was quoted" but a rate
    /// somebody kept.</para>
    /// </remarks>
    [Range(1, 60, ErrorMessage = "RateLockMinutes must be between 1 and 60.")]
    public int RateLockMinutes { get; set; } = 10;

    /// <summary>
    /// Write a captured price feed into <c>ExchangeRates</c> on a tick, standing in for the real
    /// provider until it exists. <b>Development only</b> — <see cref="DevExchangeRateFeedService"/>
    /// checks the environment as well, and both must agree before a single row is written.
    /// Default: false.
    /// </summary>
    /// <remarks>
    /// Off by default on purpose: the failure mode is a tenant reading captured prices as live ones,
    /// which nothing in the number itself gives away.
    /// </remarks>
    public bool UseDevFeed { get; set; }

    /// <summary>
    /// Path to a capture to use instead of the embedded sample. Lets a fresh payload be dropped in
    /// without a rebuild. Ignored unless <see cref="UseDevFeed"/> is on.
    /// </summary>
    public string? DevFeedPath { get; set; }

    /// <summary>
    /// Answer as though the feed had gone silent: no reading counts as inside the freshness window, so
    /// every instrument is unavailable and the counter falls back to a typed rate — while the table goes
    /// on being written. <b>Development only</b> — <see cref="ExchangeRateService"/> checks the
    /// environment as well, and both must agree before a single rate is withheld.
    /// Default: false.
    /// </summary>
    /// <remarks>
    /// <para>The lever for rehearsing an outage on a developer's machine. Shortening
    /// <see cref="MaxRateAgeMinutes"/> cannot stage one: the outside job writes the table at least once
    /// a minute, in the test database too, so some reading is always inside the window.</para>
    ///
    /// <para>Nothing is written, and while this is off the table is read exactly as it always was. A rate
    /// lock opened while it is on holds that silence for as long as it lives, and one opened before it
    /// keeps its rates — both as in a real outage. The last-known figure is still read, as it is then.</para>
    ///
    /// <para>Switched on per process, with <c>ExchangeRate__SimulateOutage=true</c> in the environment, and
    /// kept out of every appsettings file on purpose: the failure mode is a tenant that can price nothing,
    /// and a line forgotten in a settings file is how that would reach one. Outside Development it does
    /// nothing, whatever it says.</para>
    /// </remarks>
    public bool SimulateOutage { get; set; }

    /// <summary>
    /// Whether a substitute feed may price a trade when the primary has nothing usable.
    /// Default: true.
    /// </summary>
    /// <remarks>
    /// <para>A no-op on a deployment where nothing writes to a second <see cref="Provider"/> — there
    /// is nothing to fall back to, and the counter goes to typed prices either way. It earns its keep
    /// only where a second feed exists, and turning it off there is the stricter choice: one source or
    /// none.</para>
    /// </remarks>
    public bool AllowSecondaryProvider { get; set; } = true;
}
