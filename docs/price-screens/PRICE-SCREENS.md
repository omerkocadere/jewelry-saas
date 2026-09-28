# Price Screens

A shop's TV showing its own buy and sell prices, live. Issue #242, phase 1.

## How the parts fit

```
TV browser  /tv (features/price-screens/tv)          phone  /admin/price-screens (…/admin)
   │  POST screen/pairing → 6-digit code                │  POST /api/PriceScreens {code, store, name}
   │  POST screen/pairing/complete (polls)  ◄── claimed ─┘  PriceScreenPairings (in memory)
   │  ← screen cookie                                    │  GET/PUT/DELETE — TenantAdmin
   │  GET screen · GET screen/stream (SSE)
   ▼
GetPriceScreenQuery ── PriceScreenSheet   (the screen's config: 10 min, tagged)
                    └─ PriceScreenQuotes  (the shop's prices: 3 s, shared by all its TVs)
                    └─ PriceScreenBoard.Compose (pure: which rows, in board order)
PriceScreenStream   ── re-asks every 3 s in a fresh scope, sends on change, pings every 30 s
```

Backend under `Application/PriceScreens/`, the TV's endpoints and the admin's in one group
(`Api/Endpoints/PriceScreens.cs`), the loop in `Api/Common/PriceScreenStream.cs`. Scaling and shutdown:
[SSE-SCALING.md](../platform/SSE-SCALING.md). Caching: [CACHE-SYSTEM.md](../platform/CACHE-SYSTEM.md).

## Rules

**The board prices through the counter's door.** Every figure is `IValuationService.ValueAsync` for one
unit on each side — the same call a fiş line makes — so the TV's price and the POS price cannot differ.
Nothing under `PriceScreens/` does price arithmetic.

**The board carries prices only.** No milyem, çarpan, margin or spread reaches the payload; a buy and a
sell per row are what the shop shows the street anyway.

**A TV is not a user.** It authenticates with a cookie of its own scheme (`PriceScreenAuthentication`:
`.KuyumSmart.Screen`, path `/api/PriceScreens/screen`, 400-day sliding) carrying `tenant_id`,
`store_id` and `screen_id`. `PriceScreenPolicy` names only that scheme, so a screen cookie opens no staff
endpoint and a staff cookie opens no screen endpoint. `ICurrentUser` reads `tenant_id` from it like any
other principal, so the tenant filter applies as usual.

**Its answers decide the TV's state.** 401 or 404 → pairing code (a removed screen's 404 also signs its
cookie out); 403 `PriceScreen.Subscription.Inactive` → paused notice while the shop is `PaymentOnly` and
not VIP; anything else keeps the board and backs off. The stream ends with `screen-closed` when the
screen is removed or the shop pauses, and the TV asks again.

**An honest screen shows no figure it cannot stand behind.** A row whose rate is missing comes as
`null` and reads "Sorunuz"; a TV that hears nothing for 60 s (`STALE_AFTER_MS`, two missed pings) takes
every figure down and says to ask.

**Currencies are off until the owner accepts the legal notice.** Turning them on requires
`AcceptLegalNotice` and stamps who and when (`TenantSettings.PriceScreenCurrencyConsentAt/By`); turning
them off asks nothing. `PriceScreenBoard.Compose` drops every `Cash` row while they are off, and always
drops the quote currency's own row. The kur is the shop's side of the market plus its own margin — see
[VALUABLES-AND-VALUATION.md](../pos/VALUABLES-AND-VALUATION.md) § Tenant Rates.

**Online is the server's call.** An open stream stamps `LastSeenAt` on connect and every
`PriceScreenPresence.TouchEvery`; the admin list's `IsOnline` reads it against `OnlineWithin`, on the
server's clock. Change one interval and the other follows.

## Traps

**Pairing codes live in one process's memory** (`PriceScreenPairings`, a singleton). A code opened on
one server can be claimed only on that server, and a restart forgets every pending code — harmless on
one server, where the TV simply shows a new one. On more than one instance the pairing endpoints need
sticky sessions or a shared store; the stream itself does not.

**A 401 under `/api/PriceScreens/screen` is the TV's own answer, not a session ending.** The auth
interceptor exempts it (`isPriceScreenEndpoint`); without that, a staff member with the app open in the
same browser would be logged out by the TV tab.

**The TV page sits outside the app's theme.** It toggles `.dark` on `<html>` for its board's theme and
puts it back on leaving, without touching the preference `ThemeManager` stores.

## Deliberately not built

- **No ons (XAU) and no currency beyond USD and EUR** — the board shows what the shop trades.
- **No burn-in protection** — the owner judged it unnecessary for today's TVs.
- **Phases 2 and 3 of #242** — a live showcase from stock, a QR to the shop's page, a daily story image.
