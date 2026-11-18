# Price Screens

A tenant's TV showing its own buy and sell prices, live — and the same board in the app, for the tenant's
own people (Canlı Fiyatlar, `/live-prices`). Issue #242, phase 1.

## How the parts fit

```
TV browser  /tv (features/price-screens/tv)          phone  /admin/price-screens (…/admin)
   │  POST screen/pairing → 6-digit code                │  POST /api/PriceScreens {code, store, name}
   │  POST screen/pairing/complete (polls)  ◄── claimed ─┘  PriceScreenPairings (in memory)
   │  ← screen cookie                                    │  GET/PUT/DELETE — TenantAdmin
   │  GET screen · GET screen/stream (SSE)
   ▼
GetPriceScreenQuery ── PriceScreenSheet.ForAsync (the screen's half + the tenant's half: 10 min, tagged)
                    └─ PriceScreenQuotes  (the tenant's prices: keyed on the rate copy's stamp + the
                                            tenant's margin version, shared by every board of the tenant)
                    └─ PriceScreenBoard.Compose (pure: the screen's rows, in board order)

app  /live-prices (features/price-screens/live) — any tenant role, under the person's own session
   │  GET live · GET live/stream (SSE)
   ▼
GetLivePricesQuery  ── PriceScreenSheet.TenantAsync · PriceScreenQuotes (the same entry as the TVs')
                    └─ PriceScreenBoard.ComposeTenant (pure: the default rows)

PriceScreenStream   ── one loop per open board, its Source naming the query it asks and the TV it
                       keeps present (none for the app): wakes on a signal or a 5 s fallback, sends on
                       change, pings every 30 s
        ▲
        │ IRateFeed.ChangedAsync
RateFeedWatcher     ── reads the newest Id on ExchangeRates every 1 s, advances RateFeed.Version on a new row
```

Backend under `Application/PriceScreens/`, the TV's endpoints, the app's board and the admin's in one
group (`Api/Endpoints/PriceScreens.cs`), the loop in `Api/Common/PriceScreenStream.cs`, the watcher in
`Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs`. On the client, a TV and the app's page share
one line to the server (`features/price-screens/board-line.ts`) and differ only in what a refused read
means. Scaling and shutdown:
[SSE-SCALING.md](../platform/SSE-SCALING.md). Caching: [CACHE-SYSTEM.md](../platform/CACHE-SYSTEM.md).

## Rules

**The board prices through the counter's door.** Every valuable's figure is `IValuationService.ValueAsync`
for one unit on each side — the same call a fiş line makes — so the TV's price and the POS price cannot
differ. The has line comes from the same engine (`QuotePureGoldAsync`). Nothing under `PriceScreens/` does
price arithmetic.

**What a board can carry is one list** (`PriceScreenCatalog`): the has line, then the counter's own
`PriceBoardCatalog`. The prices a board draws, the edit dialog's checklist and the update validator all
read it, so a line cannot be offered and then refused. **It carries less than the counter trades:** every
gold karat (24 ayar is gram altın, the 24K row), but not Reşat and Hamit (`PriceScreenLines.CoinsOffTheBoard`)
— the counter still trades them, a board has no line for them. **What a screen shows to begin with is
shorter** (`PriceScreenDefaults.VisibleAssets`): has, gram altın, 22 and 14 ayar, the coins on the board,
silver and the two notes; the other karats are a tick on the edit dialog. A screen's saved list can still outlive the
catalog — a coin taken out of trade — so the admin list hands the dialog only keys the catalog still has
(the board skips the rest anyway), and a save never sends one back to be refused. The dialog keeps a key
it does not offer as a box — the notes, on a tenant that prices in dollars — exactly as it was, so ticking
something else never drops it. A row's `Kind` is a `PriceScreenLineKind` — the
valuable kinds a board can quote (every one but `GoldJewelry`) plus `PureGold` — not a `ValuableKind`: has is no valuable, and no drawer, tender or
valuation switch should have to refuse it.

**The has line is the tenant's has milyem × the live has rate** (`PURE:GOLD`). "Has Altın" heads every
board, and it follows the rule every other line does — the tenant's own spread over one side of the rate,
never the market's bid and ask — so it cannot quote a spread the rest of the board does not use. The two
milyem are set on Değerleme Ayarları (`TenantPureGoldRate`, alış ≤ 1 ≤ satış); with no row both sides are
the rate itself. A newly paired screen shows it first (`PriceScreenDefaults`); the migration that added it
put it on every screen that existed. Detail:
[VALUABLES-AND-VALUATION.md](../pos/VALUABLES-AND-VALUATION.md) § Tenant Rates.

**The board carries prices only.** No milyem, çarpan, margin or spread reaches the payload; a buy and a
sell per row are what the tenant shows the street anyway.

**A TV is not a user.** It authenticates with a cookie of its own scheme (`PriceScreenAuthentication`:
`.KuyumSmart.Screen`, path `/api/PriceScreens/screen`, 400-day sliding) carrying `tenant_id` and
`screen_id` — no `store_id`; no TV code reads one or filters by one. `PriceScreenPolicy` names only that
scheme, so a screen cookie opens no staff endpoint and a staff cookie opens no screen endpoint.
The cookie is authenticated only at authorization, after the request's data scope was set, so a TV's request has no
scope of its own (`None`): every read opens the cookie's `tenant_id` by hand (`InTenantAsync` in `PriceScreens`,
`PriceScreenStream`). A new TV route does the same, or it reads nothing
([TENANT-ISOLATION.md](../platform/TENANT-ISOLATION.md)).

**Its answers decide the TV's state.** 401 or 404 → pairing code (a removed screen's 404 also signs its
cookie out); 403 `PriceScreen.Subscription.Inactive` → paused notice while the tenant may not read —
`SubscriptionStatusDto.MayRead()`, the same reading of `AccessLevel` and `IsVip`
(`EffectiveAccessLevel()`) that `SubscriptionStatusMiddleware` enforces, so the two gates cannot drift;
anything else keeps the board and backs off. The stream ends with `screen-closed` when the
screen is removed or the tenant pauses, and the TV asks again. A store's screens go with the store —
`SoftDeleteInterceptor`'s store cascade removes them, so a tenant's deletion, which reaches its stores
only through that cascade, takes them too. Both cached halves of a board carry the unprefixed tenants tag
that a deletion clears, and the tenant's half reads a deleted tenant as none: a TV's board then answers 404,
the app's board and the admin list `Tenant.Get.NotFound` — never a throw on every tick of every stream
the tenant still has open.

**A TV's line reads one board at a time.** `BoardLine.start()` cancels a read still on its way before
starting another, and the owner going away cancels it too. A paired TV is asked to start again every
poll while its first read is slow; an overtaken read that landed anyway would open a second stream
nothing closes, and one refused late would flip a live TV back to its pairing code.

**The app's board is the TV's board with no screen behind it.** Every tenant role reads it under their own
session (`AnyTenantRolePolicy`); no screen chose its rows, so it lists what a new screen would
(`PriceScreenDefaults`, composed by `ComposeTenant`), and it stands in no one branch (`StoreName` is `null`). Everything else is the TV's rule: the same quotes, the
same currency consent, the same silence rule taking the figures down, Turkey time, and the same pause — a
suspended tenant still sees it (`SubscriptionStatusMiddleware.ReadOnlyPaths`), one down to its payment page
stops on the next tick (`GetLivePricesQuery` checks, as the TV's query does). A 403 is an account with no
tenant and is not retried; a 401 never reaches the page — the auth interceptor signs the person out.

**An honest screen shows no figure it cannot stand behind.** A row whose rate is missing comes as
`null` and reads "Sorunuz". The whole board comes down to "ask for today's price, since …" when the TV
hears nothing for 60 s (`STALE_AFTER_MS`, two missed pings) or when no row has a price — the feed gone
quiet — and `PricesAsOf` then falls back to the feed's newest reading, however old, so the TV can say
since when. A ping vouches for the board on screen, so the stream sends one only after a tick that
answered: a stream whose ticks keep failing falls silent and the TV's rule takes over. A TV whose open
stream goes silent starts over rather than wait for the dead connection to report itself.

**Currencies show only on a lira board, and only once the owner accepts the legal notice.** Turning them
on requires `AcceptLegalNotice` and stamps who and when (`TenantSettings.PriceScreenCurrencyConsentAt/By`),
and is refused in an impersonated session — the record would name the owner; turning them off asks
nothing. The rule is `TenantBoardSettings`' own: `Draws` drops every `Cash` row unless both hold — on the
app's board too, since a store's own computer can face its window as well as a TV can — the tenant's spread
on a foreign note is priced only against lira (see below), so a USD or EUR board's note row would be one
conversion rate on both sides — and always drops the quote currency's own row. The edit dialog's
checklist reads the same rule without the notice (`CanDraw`), so a dollar or euro tenant is offered no
notes at all, and a lira tenant is offered them with the notice explained beside them. The kur is the tenant's side
of the market plus its own margin — see
[VALUABLES-AND-VALUATION.md](../pos/VALUABLES-AND-VALUATION.md) § Tenant Rates.

**Caches key on versions, never delete.** Three keys carry a version instead of being invalidated: the
rate copy (`exchange-rate-snapshot:{RateFeed.Version}`), a tenant's margins
(`tenant-rates:{tenant day}:{margin version}`), and a tenant's board
(`price-screen-quotes:{currency}:{rate stamp}:{margin version}`). `HybridCache`'s delete is logical — it
marks entries expired as of the call, with no documented rule for a load already in flight — so a load
that started before a save could still finish after it and write the stale value back under a live key.
Versioning removes the race structurally: an old load can only ever write an old key, and a new read
always asks for the current one. The margin version and the rate stamp are counted in memory, so each
process counts them from a random origin of its own: counted from zero, a restart would build the keys
the last process wrote, and a distributed cache (L2) would hand back the margins from before the tenant's
last save as current. A board entry lives 10 s (`PriceScreenQuotes.Lifetime`) — its key moves with every
rate copy, so a longer life only keeps boards nobody can ask for. Detail:
[CACHE-SYSTEM.md](../platform/CACHE-SYSTEM.md) § Versioned keys.

**A tick is cheap by construction.** The board's cached halves (`ScreenRow`, `TenantBoardSettings`), its
prices (`ScreenQuotes`), the tenant's margin rows (`TenantRateRows`) and the rate copy (`RateSnapshot`,
frozen once per load) are sealed and `[ImmutableObject(true)]`, so `HybridCache` hands every board the one instance instead of deserializing a
copy per read. A stream compares each answer with the board it last sent as values, row by row, rather
than serializing it to tell. Its first board and its presence stamp are asked in scopes of their own, as
every tick is: an SSE response keeps the request's scope for as long as the stream runs, and with it
anything resolved there.

**A stream wakes on a signal, or a 5 s fallback.** `RateFeedWatcher` reads the newest `Id` on `ExchangeRates`
every second and advances `RateFeed.Version` only when it grows; every open `PriceScreenStream` waits on
`IRateFeed.ChangedAsync` and re-asks the moment it fires. The 5 s fallback catches everything a new row
doesn't announce: the watcher stopped, a screen or currency setting changed, midnight, a rate ageing out
of `MaxRateAgeMinutes`. The first signal is taken before the first board is asked
(`PriceScreenStream.AskFirstAsync` hands it to `Run`), so a row that lands while the stream opens — the
first read, the presence stamp, the first frame's flush — is already waiting, not left to the fallback.

**Every clock on a board is Turkey time, not the device's.** The board's own clock, "son güncelleme", the
since-text and its "is this today" check, and the TV's nightly 04:00 reload all render at +03:00
(`turkey-time.ts`, provided by the TV page and the app's page alike) — Turkey has no DST, and a TV's own
clock is routinely wrong. The backend computes the
tenant's day (`GetTenantToday`) the same way, in `Europe/Istanbul`.

**The type is sized off the price area, not guessed from the window.** The price area (`.tv-groups`) is
a size container, and the type is the smallest of a cap, its height over the fullest column's height in
ems, and its width over the ems its columns need across — all three from `boardLayout`
(`board-layout.ts`). The old rule divided a fixed `78vh` by the line count, which a portrait window's
taller header and footer overran: the prices ran up under the clock and down under "Canlı". The em
figures are the stylesheet's own line-height (1.5) and section gap (0.5); change them together.

**Two columns, short sections against the long one.** Sections stay whole, but any of them may share a
column: every split is tried and the one whose taller column is shortest wins, gold's column on the left.
A board is mostly its coins, and kept in order the best cut was gold and coins beside silver and notes —
eighteen lines against five. Portrait, or a single section, is one column.

**A price move shows as an arrow, not only a color.** `▲`/`▼` follows a row whose price changed since the
last board; column width holds steady in both orientations so the arrow never shifts other figures.

**Online is the server's call.** An open stream stamps `LastSeenAt` on connect and once a minute after
(`PriceScreenPresence.TouchEvery`); the admin list's `IsOnline` reads it against two minutes
(`OnlineWithin`), on the server's clock. Change one interval and the other follows. Only a TV's stream
stamps — a stream's `Source` names the screen it keeps present, and the app's board names none, or a
switched-off TV would read online while someone watched from a desk. The stamp never costs a board: a
failed write only logs (`PriceScreenTouch`), and a stream stamps after its tick's board is sent.

## Traps

**Pairing codes live in one process's memory** (`PriceScreenPairings`, a singleton). A code opened on
one server can be claimed only on that server, and a restart forgets every pending code — harmless on
one server, where the TV simply shows a new one. On more than one instance the pairing endpoints need
sticky sessions or a shared store; the stream itself does not. A tenant's margin version
(`TenantRatesVersion`) is the same kind of state and the same risk, one save deep — see
[SSE-SCALING.md](../platform/SSE-SCALING.md) § The single-server trap. `RateFeed.Version` looks the same
but is not: it mirrors a shared table, so a second server's own watcher converges to it within about a
second on its own.

**Pairing has two budgets, not one.** Opening a code (`POST screen/pairing`) is limited to
`RateLimitPolicies.PriceScreenCode` — 10/min per client network. Claiming one
(`POST /api/PriceScreens`) is limited to `RateLimitPolicies.PriceScreenClaim` — 10/min per user, so one
account guessing another tenant's waiting code cannot brute-force it. Polling for a claim's answer
(`POST screen/pairing/complete`) carries no policy of its own; the code's own secret is the guard, and it
answers under the global limit alone.

**The pairing table is bounded, and never full for a TV that is asking.** It holds at most 10,000 codes
(`PriceScreenPairings.MaxWaiting`). The per-network budget cuts IPv6 at /64 and a single /56 holds 256 of
them, so a flood can reach any cap; a full table therefore does not refuse — the unclaimed code its TV
asked about least recently makes way. A flood's codes nobody asks about go first, and a TV asking every
four seconds is the last to go. Every open also forgets a code nobody has asked about for a minute
(`Abandoned`), which no phone could claim anyway. A code is dropped under the claim's lock, so a claim
racing the drop lands first or finds the code gone. The one refusal left (`PriceScreen.Pair.Unavailable`)
is a table full of claimed codes.

**A code is claimable only while its TV is asking about it** (`PriceScreenPairings.Watched`, 10 s against
a 4-second poll). `Collect` (1 min) covers two things: a claimed code stays collectable past its expiry,
and once collected, the same TV secret gets `Paired` again for another minute — a "paired" answer lost on
the way back still reaches the TV, and nobody else can claim the code in that window. The TV never
retires a code on its own clock; the server's 404 does. Otherwise a claim could land on a code no TV is
showing any more and pair a screen nobody collects.

**An unpaired TV falls quiet after 30 minutes** (three codes at the 10-minute lifetime) and stops opening
codes or asking about them until a key, a touch or a click starts it over — a screen pulled off a wall or
abandoned mid-setup must not poll the server forever. It is decided when a code is gone, not on a timer:
past the half hour the next code is simply not opened, so the TV never goes dark on a code someone may be
typing. The TV asks one question at a time, each dropped after 10 s unanswered — a slow network cannot
open two codes and swap the one on screen — and passes a pairing on once per code, though the server
repeats "paired" for a minute. A TV the admin removes goes back to pairing the
same way an expired cookie does (`screen-closed` → 401/404 on its next read), so it is bound by the same
30-minute rule rather than polling forever with nobody watching.

**A TV's browser may also hold a staff session** — a mini-PC behind the TV, a laptop that doubles as
the counter. Everything before authorization sees that session, not the TV. So under
`/api/PriceScreens/screen`: `SubscriptionStatusMiddleware` whitelists the path (the screen decides its own
pause, so no 402 ever reaches a TV), every request the TV sends carries the `SESSIONLESS` context token
(`screenRequest()`) so the auth interceptor ignores its 401, and logs and the rate limiter may name that
staff user.

**The app's full screen is not a TV.** It draws the TV's board, but on the person's own session, and an
account holds one session at a time: the owner logging in on their phone signs the computer behind the TV
out at its next reconnect. A screen meant to stay up is paired at `/tv`, which works in any desktop
browser and keeps its own cookie.

**A logo has no minimum size.** It goes through the product-photo decoder, whose floor is 200 px on
both sides — which refused an ordinary 600 × 120 sign. `TenantLogoStorage` passes a floor of 1; the
format, the 5 MB file size and the 8000 px ceiling stay the photo's. What matters on a board is the
shape: the header is a strip, the logo is drawn at its height (7vh) and its width follows up to 40vw. So
the card recommends about 3:1 (1200 × 400), and when a picked file is taller than it is wide or more than
8:1 across (`logoShape`, read in the browser) it says how it will look and asks before uploading — the
owner decides. Stored under `{ImageKeyPrefix}/{tenantId}/branding/` as WebP, 512 px on the longest side.

**The TV page sits outside the app's theme.** It toggles `.dark` on `<html>` for its board's theme and
puts it back on leaving, without touching the preference `ThemeManager` stores.

## Deliberately not built

- **No ons (XAU) and no currency beyond USD and EUR** — the board shows what the tenant trades.
- **No burn-in protection** — the owner judged it unnecessary for today's TVs.
- **Phases 2 and 3 of #242** — a live showcase from stock, a QR to the tenant's page, a daily story image.
- **A database-to-application notification** (`SqlDependency`, `sp_invoke_external_rest_endpoint`, an HTTP
  step on the writing job) — `RateFeedWatcher`'s 1 s poll already reaches a new row within a second, the
  feed itself writes every ~4 s on weekdays, and the clock-driven work (midnight, subscription checks)
  still needs a loop regardless of how a rate change is heard.
- **A "Delayed" badge keyed on `RateDate` instead of `QueryDate`** — the gap it would flag never opens
  inside tenant hours (see EXCHANGE-RATE-SERVICE.md § Why 20 and not 15); the one freshness rule that
  matters in practice is `MaxRateAgeMinutes` against `QueryDate`.
