# Exchange Rate Service — Reference Guide

Every price the application reads off the market feed comes through here: product pricing, valuation,
sale settlement, and the health screens.

**Updated:** August 2026

---

## Overview

Rows land in `ExchangeRates` from a job outside this codebase — measured 2026-09-22 → 29, weekdays
write roughly every 4 s and weekends every 30 s. Nothing in the application writes them in production;
`DevExchangeRateFeedService` writes a captured payload in Development only, and only when `UseDevFeed`
is also on.

The read side answers two different questions:

| Question | Entry point |
| --- | --- |
| What does this cost? | `GetMetalRatesAsync`, `GetPairSnapshotAsync`, `GetConversionRatesAsync`, `GetMetalGramRateAsync` |
| And can we believe it? | `GetPairSnapshotAsync` — diagnostics for the status bar and platform dashboard |

---

## Architecture

The rules live in `Domain`, where they can be tested without a database. `Infrastructure` holds only
the plumbing.

```
Domain/ExchangeRates/            pure — no DB, no options, no I/O
  ExchangeRate        the stored row
  CurrencyCode        every instrument a feed quotes (14 members; coins are not among them)
  Provider            Harem = 1, Secondary = 2 — value order is priority order
  ProviderStatus      Valid / Anomalous / Missing
  RatePairs           metal + currency -> CurrencyCode; cross-pair + direction
  RateBaseline        the median a reading is judged against
  RateVerdict         is this reading usable, and how far has it drifted
  PairSnapshot        every feed on one instrument + which one to trade on

Infrastructure/Services/ExchangeRates/
  RateStore           the only code that reads the ExchangeRates table
  ExchangeRateService caching and composition, nothing else
  ExchangeRateOptions thresholds, hot-reloaded via IOptionsSnapshot
```

`ExchangeRateService` decides nothing. It loads a snapshot, asks `RateVerdict` what to make of each
reading, hands the results to `PairSnapshot`, and serves the answer.

---

## Providers

`Provider` is ordered by priority: the lowest value is the primary feed, anything above it is a
substitute taken only when the ones before it have nothing usable.

**Only the primary is named.** Harem is a real source. The second slot deliberately is not: whether
anything writes into it is a deployment fact, not a fact about this application. Naming a vendor there
had spread the assumption into an enum, a DTO field, a dashboard column and a product-row label, each
asserting a feed that on every current deployment sends nothing — so the dashboard drew a permanently
empty column and people learned to read past it.

Which feeds appear in a `PairSnapshot`:

- **The primary always.** Reported `Missing` when it has gone quiet, because that is an incident.
- **Every other feed only when it has data.** Absent, not empty, when nothing writes to it.

A usable primary reading is taken even when a substitute disagrees with it. Two feeds quoting a
fast-moving metal seconds apart differ routinely, and letting that block a sale would close the
counter during exactly the volatility a tenant needs a price for. Disagreement surfaces as each feed's
own deviation instead.

---

## Configuration

Bound from the `ExchangeRate` section, validated by `[Range]` annotations with `ValidateOnStart()`.
Read through `IOptionsSnapshot`, so an edit to `appsettings.json` takes effect on the next request
without a restart.

| Property | Type | Default | Range | Description |
| --- | --- | --- | --- | --- |
| `MaxDeviationPercentage` | `int` | 5 | 1–100 | Distance from the baseline that makes a reading `Anomalous`. |
| `MaxRateAgeMinutes` | `int` | 20 | 1–43200 | **How old a rate may be and still be charged.** A feed with nothing newer reads `Missing` and serves no price. |
| `SnapshotRowsPerPair` | `int` | 10 | 2–100 | Rows loaded per (feed, instrument). Row 1 is the reading; rows 2–N are its baseline. **This, not the window, sizes the baseline.** |
| `SnapshotCacheTtlSeconds` | `int` | 5 | 1–300 | `HybridCache` TTL — fallback when `RateFeedWatcher` is not running. The snapshot's key already carries the watcher's `RateFeed.Version`, so a new row reaches the next request within about a second regardless of this TTL. |
| `RateLockMinutes` | `int` | 10 | 1–60 | **How long a rate lock holds the copy a basket was priced on.** Read when the lock is opened. Adds to `MaxRateAgeMinutes`: the oldest rate a fiş can be sealed at is the two together. |
| `AllowSecondaryProvider` | `bool` | true | — | Whether a substitute may price a trade when the primary cannot. A no-op where no second feed exists. |
| `UseDevFeed` | `bool` | false | — | Development only, and `DevExchangeRateFeedService` checks the environment too. |
| `SimulateOutage` | `bool` | false | — | Development only, and `ExchangeRateService` checks the environment too. Answers as though no reading were inside the freshness window — see **Rehearsing an outage**. |

**Per-environment.** `appsettings.json` sets `MaxRateAgeMinutes` to 20. Development overrides it to
**14400** so hand-seeded rows (`tools/demo-data/`) survive ten days. Production and Staging declare no
`ExchangeRate` section, so both inherit 20. Read the Development value literally: dev will price
against a days-old quote, which is fine there and would not be in production.

**Why 20 and not 15.** The window has to outlast the feed's slowest *normal* cadence. The 2026-08-29/30
measurement behind the original 15-minute weekend gap no longer holds: a 2026-09-22 → 29 read of
`ExchangeRates` found writes roughly every 30 s even on weekends, and inside tenant hours (08:00–22:00)
no write gap over 2 minutes at all — every longer gap sits between 23:55 and 04:30, the worst ~17 min.
Twenty minutes stands today on its other reason: it covers a short interruption without dropping the
counter to a typed price over a gap the feed recovers from on its own.

> **`MaxRateAgeMinutes` was `AnomalyWindowMinutes` until Aug 2026.** One knob gates freshness, bounds
> the scan, and caps the baseline age, and the old name advertised only the last and least of those.
> It invited the change that had already happened: widening it to "relax anomaly detection", which
> silently widened how stale a chargeable price could be.

### Rehearsing an outage

The counter's outage flow — the rate typed by hand, a scanned piece asked its price, a lock opened in the
silence — cannot be staged by shortening `MaxRateAgeMinutes`: the outside job writes the table at least
once a minute, in the test database too, so some reading is always inside the window. `SimulateOutage` is
the lever. Start the process with the environment variable `ExchangeRate__SimulateOutage=true`:

- **Development only.** The environment and the option must both agree, as for `UseDevFeed`. Anywhere
  else the option does nothing, whatever it says.
- **Every reader meets the same silence.** `ExchangeRateService.LoadAsync` — the one place a copy of the
  table comes from — hands out a copy with no reading in it, so a live read, the price boards and the
  status all report every instrument unavailable, and a rate lock opened meanwhile holds that silence
  for as long as it lives. A lock opened before it keeps its rates. `GetLastKnownMetalGramRateAsync`
  still answers. All of it as when the outside job has really stopped.
- **Nothing is written**, the cache is neither asked nor filled, and while the option is off the table is
  read exactly as before.
- **In no appsettings file, on purpose.** It is switched on per process; a line left behind in a settings
  file is how a silent feed would reach a machine nobody meant it for.

---

## Reading the table

`RateStore` is the only code that touches `ExchangeRates`. EF cannot express top-N-per-group, so the
query is written by hand:

```sql
SELECT r.[Id], r.[Provider], r.[CurrencyCode], r.[BuyingPrice], r.[SellingPrice], r.[RateDate], r.[QueryDate], r.[SourceSymbol]
FROM (VALUES (1),(2)) AS p([Provider])          -- built from the Provider enum
CROSS JOIN STRING_SPLIT(@codes, ',') AS c       -- built from the CurrencyCode enum
CROSS APPLY (
    SELECT TOP (@rows) ...
    FROM [ExchangeRates] AS e
    WHERE e.[Provider] = p.[Provider]
      AND e.[CurrencyCode] = c.[value]
      AND e.[QueryDate] >= @cutoff
    ORDER BY e.[QueryDate] DESC, e.[Id] DESC
) AS r
```

**One seek per instrument, not one scan per window.** The previous shape ranked every row in the
freshness window with `ROW_NUMBER()` and then discarded all but the newest few — roughly thirty rows
read for each one kept, and a cost that grew with `MaxRateAgeMinutes`, so widening the window in
Development quietly made the read enormous. `CROSS APPLY … TOP (n)` asks for exactly the rows it uses
and its cost no longer depends on how far back the window reaches.
`IX_ExchangeRates_Provider_CurrencyCode_QueryDate` covers both the predicate and the ordering.

**Unknown symbols cannot take the feed down.** The join is driven from our own enums outwards, so a
symbol the writer invented is never selected. Materialising one would throw while building the shared
snapshot and fail *every* instrument at once, not merely the unknown row.

Only parameters carry caller input. The provider list is the one piece of generated text, and it is
built by casting an enum to `int`.

---

## Caching

Two layers, both in `ExchangeRateService`:

1. **Per request** — a field, so the fourteen instruments the status screen asks about cost one
   read between them.
2. **Process-wide** — `HybridCache`, keyed `exchange-rate-snapshot:{RateFeed.Version}`. `RateFeedWatcher`
   (`Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs`) reads the newest `Id` on `ExchangeRates` every
   second and advances `RateFeed.Version` only when it grows, so a new row reaches the next load within
   about a second and every load carries a stamp (`GetSnapshotStampAsync`) other caches key on
   ([CACHE-SYSTEM.md](../../../../../docs/platform/CACHE-SYSTEM.md) § Versioned keys). The version is a
   new key, not a delete — an old load can only ever write an old key, never overwrite a newer one.
   `SnapshotCacheTtlSeconds` is what still applies if the watcher stops. It also collapses a stampede: on
   a cold cache one request loads and the rest wait on it. Whether the watcher is reading right now is the
   `rate-feed` health check's to say.

The cache holds rows and baselines, never verdicts. Judging happens per read, so a change to
`MaxDeviationPercentage` applies on the next request instead of waiting for the snapshot to turn over.

**Rate locks.** A basket is priced over several requests and its fiş sealed on one more, and all of them
have to read one copy. `OpenLockAsync` files the copy the request read in `RateLocks` (singleton, in
memory, swept on every open) under a new id for `RateLockMinutes`. A later request that carries the id is
pinned to that copy by `RateLockBehaviour` (`TryPin`) before its handler runs, and every method here then
answers from it — the cache and the feed's version are not asked. Pinning comes before the first read or
it throws; an unknown or expired id is refused as `RateLock.Expired` (409). The copy is immutable, so a
lock is an id and a reference. A restart forgets every lock, which the counter sees as an expired one.
`GetLastKnownMetalGramRateAsync` is not part of the copy and stays live.

---

## Judging a reading

`RateBaseline.From` takes the median of the rows preceding the one being judged, dropping any with a
non-positive price.

**Median, not average.** The baseline is drawn from the ticks before the one it judges, so a corrupt
tick sits in the baseline of every tick after it. Under an average, one row at twice the real price
lifted a ten-row baseline by about a tenth — past `MaxDeviationPercentage` — and the *correct* rates
behind it were rejected until the bad row aged out: one bad tick cost ten ticks of live pricing, with
nothing in the logs to distinguish it from a genuinely bad feed. A median is unmoved by one outlier
while still flagging it. The cost is a slower reaction to a real move (~5 ticks rather than 2), and a
real 6% move inside half a minute is not the failure this pipeline sees.

`RateVerdict.For` then returns a status and the deviation:

| Status | Condition |
| --- | --- |
| `Missing` | Nothing was read inside `MaxRateAgeMinutes`. |
| `Anomalous` | Either leg is non-positive, **or** deviation exceeds `MaxDeviationPercentage`. |
| `Valid` | Positive on both legs and inside tolerance, or with no baseline to compare against. |

Both legs are checked, not just the one the caller reads: metals price off the bid and fiat
conversions off the ask, so a feed that zeroes one while leaving the other plausible would otherwise
pass.

A null baseline skips the check rather than failing it. Just after a gap there is nothing to compare
against, and refusing to price then would keep the counter shut for as long as it takes to fill one.

Freshness is not re-checked after loading. Every row in the snapshot survived the SQL cutoff, and
re-testing the clock against a cached snapshot reports a feed as silent while its newer row already
sits in the database.

---

## The status contract

`GET /api/ExchangeRates/status` returns `ExchangeRateStatusDto`. Per-feed detail is SuperAdmin-only;
`Providers` comes back empty for everyone else.

```jsonc
{
  "pair": "HAS/TRY",
  "price": 7000,
  "isFallback": false,
  "provider": "Harem",
  "rejectionReason": null,          // localized, null when there is a price
  "providers": [                     // only the feeds that reported
    {
      "provider": "Harem",
      "status": "Valid",
      "rate": { "buyingPrice": 7000, "sellingPrice": 7000, "queryDate": "...", "sourceSymbol": "ALTIN" },
      "deviationPercent": 0
    }
  ]
}
```

`ProviderQuote` is **deliberately not the `ExchangeRate` entity**. Serving the entity put its primary
key and storage columns on the public API, which made every migration a breaking contract change.
Field names match the entity so the narrowing cost consumers a type, not a rewrite.

`sourceSymbol` is the feed's own name for the instrument. It is the one part of the pipeline no price
could reveal: a rate arriving from the wrong symbol looks exactly like one arriving from the right
symbol.

**Rejection reasons are localized in the Application layer**, not where the decision is made. The rule
that rejected a rate is domain logic and has no business knowing what language anyone reads. Keys live
in `Api/Resources/Localization/AppTranslations.{tr,en,de}.json` under `ExchangeRate.Rejection.*` and
`ExchangeRate.Status.*`. This used to be a Turkish literal inside the rate service, which told a German
tenant in Turkish that its gold price was missing.

---

## Database

`ExchangeRate` is **global, not tenant-scoped** — rates are the same for every tenant, so the snapshot
cache uses one key with no tenant prefix.

`CurrencyCode` is stored as its name (`nvarchar(20)`); `Provider` as its numeric value, so the member
names are free to change and the numbers are not. Two indexes back the read: a standalone one on
`QueryDate` with includes, and the composite `(Provider, CurrencyCode, QueryDate)` the `CROSS APPLY`
seeks on.

---

## Tests

| Test | Kind | What it pins |
| --- | --- | --- |
| `RateStoreTests` | Testcontainers (real SQL Server) | Top-N per pair; the window cutoff; feeds read independently; a feed with no rows is absent; the baseline excludes the row it judges; ties broken deterministically |
| `PairSnapshotTests` | pure | Primary preferred; substitute carries a broken primary; no fallback when disallowed; an unwritten feed is absent; a silent primary is still reported |
| `RateVerdictTests` | pure | Zeroed legs; tolerance boundaries; no baseline skips the check |
| `RatePairsTests` | pure | Every metal and cross-pair; gold resolves to has, never a bar |
| `RateBaselineTests` | pure | One corrupt tick moves nothing but is still caught |
| `ExchangeRateServiceTests` | Testcontainers (real SQL Server) | A new row reaches the next request; a pinned request answers from its lock's copy; `SimulateOutage` silences every reader in Development and does nothing anywhere else |

`RateStoreTests` needs Docker. Without it they report **skipped**, not failed — so check the skip count
before trusting a green run.

---

## Source files

```
Domain/ExchangeRates/          ExchangeRate, CurrencyCode, Provider, ProviderStatus,
                               RatePairs, RateBaseline, RateVerdict, PairSnapshot, ExchangeRateErrors
Infrastructure/Services/ExchangeRates/
                               RateStore, ExchangeRateService, ExchangeRateOptions, RateLocks,
                               DevExchangeRateFeedService, HaremFeedMapper
Application/Common/Interfaces/Services/
                               IExchangeRateService, RateResults
Application/ExchangeRates/     GetStatus/, GetMetalGramRate/
Api/Endpoints/ExchangeRates.cs
Infrastructure/Data/Configurations/ExchangeRateConfiguration.cs
```

---

## Future considerations

- **Retention — and the nightly lock it takes.** The outside job keeps seven days: measured 2026-10-01 on
  prod, the oldest row was 7 days old, and one `DELETE` between 02:30 and 02:34 (+03:00) took the table
  from 3.10 M rows to 2.63 M. The database runs without read-committed snapshot, so for those minutes every
  reader of `ExchangeRates` waits: `RateFeedWatcher`'s poll timed out six times in a row at 30 s, and a
  price read in that window would too. Nobody sells at 02:30, which is why nothing broke. The fix is the
  job's, not this app's — delete in small batches (`DELETE TOP (5000)` in a loop) so the lock never
  escalates to the table — or the database's: `READ_COMMITTED_SNAPSHOT ON` lets readers see the last
  committed rows instead of waiting, a database-wide change to weigh on its own.
- **A second feed.** Nothing in the code needs changing to accept one beyond writing rows with
  `Provider = 2`; the snapshot, the DTO and the dashboard all pick it up. Give it a real name at that
  point.
