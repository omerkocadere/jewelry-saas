# Load tests

Both tools run against a backend in Development — the KuyumSmartTest database — and pair a screen the
way a real TV does (`price-screen-session.mjs`), as the TenantAdmin from `.claude/settings.local.json`.
Each removes its screen at the end.

```powershell
# Terminal 1 — the backend, in Development (never --no-launch-profile: that boots Production)
cd src/backend/Api; dotnet run

# Terminal 2 — credentials from .claude/settings.local.json, never committed
$env:KUYUMSMART_TENANTADMIN_EMAIL = '…'; $env:KUYUMSMART_SHARED_PASSWORD = '…'
```

## `price-screen-streams.mjs` — many TVs, one tenant

Holds N price-screen SSE streams open against a running backend. It pairs one screen, opens every
stream under that screen's cookie, prints a line a minute, and removes the screen at the end.

```powershell
node tools/load-tests/price-screen-streams.mjs --count 300 --minutes 30 --ramp 120
```

Exit code 0 means every stream opened and none errored.

### What it proves

A stream does not poll the prices. `RateFeedWatcher` reads `MAX(Id)` on `ExchangeRates` once a second
for the whole process, and every open stream wakes when it grows — or after a 5 s fallback, for what a
new row does not announce. What a woken stream asks for is cached per tenant: the board
(`PriceScreenQuotes`) is keyed on the rate copy's stamp and the tenant's margin version, so all of a
tenant's TVs share one computation per rate copy, and the screen's settings (`PriceScreenSheet`) are read once
until a save clears them. See [PRICE-SCREENS.md](../../docs/price-screens/PRICE-SCREENS.md).

So **the database load must not grow with the number of screens** — with one deliberate exception:
each open stream stamps its screen's `LastSeenAt` once a minute (`PriceScreenPresence.TouchEvery`), so
the admin list can say which TVs are on.

### What to watch while it runs

- **Database queries.** In Development EF logs every command, so count them per minute in the
  backend's output, once with `--count 1` and once with `--count 300`:
  `Select-String 'Executed DbCommand' backend.log | Measure-Object`. Break the count down by the SQL
  under each line — this is what each kind should cost:

  | Kind | SQL | Expected |
  | --- | --- | --- |
  | Watcher | `SELECT MAX(CAST([e].[Id] AS bigint)) FROM [ExchangeRates]` | 60/min, whatever the load |
  | Rate copy | `… CROSS JOIN STRING_SPLIT(@codes, ',') …` | one per feed write the watcher sees, while any screen asks (~15/min on a weekday) |
  | Presence | `UPDATE [p] SET [p].[LastSeenAt] …` | one per open stream per minute |
  | Margins | `FROM [Tenant{Gold,SilverBar,Coin,Fine,Currency,PureGold}Rates]` | six per tenant when its cache turns over (every 10 min in process), ~0 |

  Everything but the presence line should read the same at `--count 1` and `--count 300`. Every
  stream here shares one screen, so every presence stamp lands on one row and a burst of them queues
  on its lock — `Long Running Request: TouchPriceScreenCommand` warnings in the log. That is this
  tool's one-screen shape, not what 300 separate TVs cost.
- **CPU and memory** of the backend process: `Get-Process -Id <pid> | Select-Object CPU, WorkingSet64`,
  or `dotnet-counters monitor -p <pid> --counters System.Runtime,Microsoft.AspNetCore.Hosting`.
- **The streams.** `boards` grows whenever the feed moves, `pings` every 30 s on a quiet feed;
  `errors`, `closed` and `refused` should stay 0.

The global rate limit admits 300 requests a minute per address; `--ramp 120` keeps the connects
under it.

## `price-screen-latency.mjs` — a new rate, on the screen

Times how long a new exchange-rate row takes to reach a TV: from the INSERT to the first board the
screen's stream sends that includes it. The target is p95 ≤ 1.5 s.

```powershell
node tools/load-tests/price-screen-latency.mjs --samples 20 --gap 6 --jitter 1
```

It pairs one screen and opens its stream. Per sample it writes one Provider-1 `HAS_ALTIN` row through
`sqlcmd` — the latest row's buy and sell moved by ±0.50 TL, up and down in turn, far inside the 5 %
anomaly check, with `RateDate = QueryDate = SYSDATETIMEOFFSET()` — and waits for the first board whose
`pricesAsOf` is that row's `QueryDate` or newer (the feed may write a newer row meanwhile; the screen
could only show that one once it had caught up past ours). It prints each sample, then p50, p95 and
max, and exits 0 when none was missed, p95 is on target and the cleanup finished. At the end it deletes
every row it wrote, by Id, and removes the screen — Ctrl+C included. The two steps run independently,
so a dead database session never keeps the screen and a failed removal never keeps the rows; a step
that fails, or gets no answer within 30 s, says so, and a DELETE that could not run prints the ids to
remove by hand.

- **Test database only.** The connection comes from `ConnectionStrings__TestConnection` in
  `src/backend/Api/.env`, is never printed, and the tool refuses to run unless its database is
  `KuyumSmartTest`. It needs `sqlcmd` on the PATH.
- **Why the jitter.** A sample's wait starts from the board before it, and that board lands just after
  a watcher tick — so with a fixed gap every INSERT also lands just after one and waits out nearly the
  whole second. `--jitter 1` (the default) adds up to a second at random and spreads the INSERTs
  across the tick; `--jitter 0` measures that worst case on purpose.
- Each sample reports `fromSentMs` (from sending the INSERT — the figure the percentiles use),
  `fromAnsweredMs` (from the database acknowledging it) and whether the board carried `ours` or a
  `newer (feed)` row.
