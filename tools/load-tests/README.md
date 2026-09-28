# Load tests

## `price-screen-streams.mjs` — many TVs, one shop

Holds N price-screen SSE streams open against a running backend. It pairs one screen as the
TenantAdmin, opens every stream under that screen's cookie, prints a line a minute, and removes the
screen at the end.

```powershell
# Terminal 1 — the backend, in Development (never --no-launch-profile: that boots Production)
cd src/backend/Api; dotnet run

# Terminal 2 — credentials from .claude/settings.local.json, never committed
$env:KUYUMSMART_TENANTADMIN_EMAIL = '…'; $env:KUYUMSMART_SHARED_PASSWORD = '…'
node tools/load-tests/price-screen-streams.mjs --count 300 --minutes 30 --ramp 120
```

Exit code 0 means every stream opened and none errored.

### What it proves

A screen asks every three seconds, and every screen of a shop shares one cached price-up per tick
(`PriceScreenQuotes`, 3 s) and one cached settings read (`PriceScreenSheet`, until a tag clears it).
So **the database load must not grow with the number of screens**.

### What to watch while it runs

- **Database queries.** In Development EF logs every command, so count them per minute in the
  backend's output, once with `--count 1` and once with `--count 300`:
  `Select-String 'Executed DbCommand' backend.log | Measure-Object`. The two rates should be the same
  order of magnitude, not 300× apart.
- **CPU and memory** of the backend process: `Get-Process -Id <pid> | Select-Object CPU, WorkingSet64`,
  or `dotnet-counters monitor -p <pid> --counters System.Runtime,Microsoft.AspNetCore.Hosting`.
- **The streams.** `boards` grows whenever the feed moves, `pings` every 30 s on a quiet feed;
  `errors`, `closed` and `refused` should stay 0.

The global rate limit admits 300 requests a minute per address; `--ramp 120` keeps the connects
under it.
