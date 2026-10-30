# SSE Scaling Reference

## Overview

The system has four independent SSE buses, all following the same in-process
`System.Threading.Channels` pattern. **Only the Infrastructure class ever changes**
when scaling strategies are swapped — the API, Application, and frontend layers are
untouched in every scenario.

| Bus                    | Interface               | Key              | Event type           | Use case                          |
| ---------------------- | ----------------------- | ---------------- | -------------------- | --------------------------------- |
| `QrScanEventBus`       | `IQrScanEventBus`       | `scanId` (int)   | `QrScanBusEvent`     | Real-time QR inventory scan feed  |
| `NotificationEventBus` | `INotificationEventBus` | `userId` (int)   | `NotificationSseEvent` | Per-user notification push      |
| `OrderArrivalBus`      | `IOrderArrivalBus`      | `tenantId` (int) | `OrderArrival`       | A new order rings the tenant's open tabs ([ORDER-TRACKING.md](../order-tracking/ORDER-TRACKING.md)) |
| `OrderChangeBus`       | `IOrderChangeBus`       | `tenantId` (int) | `OrdersChanged`      | A changed order refreshes the tenant's open lists, no ring |

All four derive from `ChannelFanOutBus<T>`: multiple concurrent subscribers per key (multi-tab) via
`ConcurrentDictionary<int, ImmutableArray<Channel<T>>>`. The two order buses are Bounded(100). The arrival bus drops
the oldest like the scan's: a missed ring costs nothing, as any later arrival has the list and the counts read anew.
The change bus cannot: a change says whether it may have moved the possible duplicates, and the ones after a lost one
need not say it again. So a tab that falls 100 changes behind is let go (`OrderChangeBus`): its stream ends, perhaps
a kept change or two short, which costs nothing, as its reconnect's `initial-state` is the client's resync and reads
everything anew. Their publisher is also the
Hangfire sync job, so on several servers a ring or change is heard only by tabs on the server that ran the job.

**One stream per tab.** The order buses have no endpoint of their own: `/api/Notifications/stream` subscribes a tenant
user to them too and merges them with the bell's into one reader (`ServerSentEventStream.Merge`, the two order buses
first), each event under its own type (`notification`, `order-arrived`, `order-changed`). Over HTTP/1.1 (the dev server on `localhost`) a browser allows six connections per
host across all its tabs; a second stream per tab filled that pool at the third tab and left ordinary requests
pending. Add a new live feed to this stream the same way rather than opening another.

A third stream, the price board's (a TV's, or the app's own), has no bus at all — see below.

---

## QR Scan Bus

The active implementation is `QrScanEventBus` in `Infrastructure/Services/`, backed by
`System.Threading.Channels`. Each SSE client subscribes to a bounded channel keyed by
scan session ID. Command handlers publish directly to the bus; connected clients receive
events instantly with **zero database polling**.

```
Client A ──SSE──► Server 1 (QrScanEventBus in memory)
                  ▲  Publish(scanId, event)
Client B ──POST──►┘  RegisterQrScanItemCommandHandler
```

### IQrScanEventBus contract

| Method                        | Responsibility                                                            |
| ----------------------------- | ------------------------------------------------------------------------- |
| `Subscribe(scanId)`           | Returns a `ChannelReader<QrScanBusEvent>` for the SSE endpoint to consume |
| `Publish(scanId, event)`      | Writes an event to all subscribed readers for that scan                   |
| `Unsubscribe(scanId, reader)` | Releases a reader; implementation cleans up if no readers remain          |
| `Close(scanId)`               | Completes all channels for that scan (session ended — terminates SSE loops) |

Channel type: **Bounded(100), DropOldest** — a lagging tab degrades gracefully without
blocking publishers.

---

## Notification Bus

The active implementation is `NotificationEventBus` in `Infrastructure/Services/`.
Events are keyed by user ID so a notification reaches all browser tabs the user has open.
Backed by `System.Threading.Channels`; command handlers (approve/reject/create transfer)
publish after `SaveChangesAsync` so the database record is always written before the SSE
push.

```
Tab A ──SSE──► Server 1 (NotificationEventBus in memory)
Tab B ──SSE──►┘  same userId → both channels in the ImmutableArray
               ▲  Publish(userId, event)
POST ──────────┘  ApproveTransferRequestCommandHandler
```

### INotificationEventBus contract

| Method                         | Responsibility                                                              |
| ------------------------------ | --------------------------------------------------------------------------- |
| `Subscribe(userId)`            | Returns a `ChannelReader<NotificationSseEvent>`; registers an additional tab |
| `Publish(userId, evt)`         | Writes an event to all subscribed readers for that user                     |
| `Unsubscribe(userId, reader)`  | Removes only the disconnecting tab's channel; other tabs keep receiving     |

Channel type: **Unbounded** — notifications are important; DropOldest is not acceptable.
There is no `Close()` method: user sessions have no terminal event; channels are cleaned
up individually as tabs disconnect.

---

## The Price-Screen Stream — a watcher, not a bus

`/api/PriceScreens/screen/stream` (a TV) and `/api/PriceScreens/live/stream` (a person's board in the
app) are one loop per open board (`Api/Common/PriceScreenStream.cs`): it waits on
`IRateFeed.ChangedAsync`, re-reads the board in a fresh DI scope the moment that fires (or after a 5 s
fallback if it never does), and sends only when the board changed, pinging every 30 s. `RateFeedWatcher`
(`Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs`) is what fires the signal: a `BackgroundService`
that reads the newest `Id` on `ExchangeRates` every second and advances the process-local `RateFeed.Version`
whenever it grows. Its cost is one board read per tenant per tick — every board of a tenant, TV or app,
shares one `PriceScreenQuotes` entry, keyed on that rate version and the tenant's margin version
([CACHE-SYSTEM.md](CACHE-SYSTEM.md)). Re-measure with `tools/load-tests/price-screen-streams.mjs` before
changing the watcher's interval, the fallback, or that cache.

**The single-server trap.** `RateFeed` and `TenantRatesVersion` are both singletons, but not the same
kind of state. `RateFeed.Version` is a mirror of a shared table — a second server's own watcher polls the
same `ExchangeRates` row and converges to the same version within about a second, so nothing crashes and
nothing goes stale there; a stream still gets its 5 s fallback regardless. `TenantRatesVersion` has no
table behind it — it only moves when `SaveValuationSettingsCommand` calls `Advance` in that process, so a
save handled by server A never reaches server B's counter. Server B keeps caching a tenant's margins under
its old, unmoved key, and a TV or a counter request landed on B can read the pre-save margin for up to
that cache's own lifetime after the save — nominally `TenantRateSheet.Lifetime` (1 h), actually capped at
10 min by `HybridCacheService`'s L1 ceiling today. The same key drives `PriceScreenQuotes`, so a board on
B inherits it. Sticky sessions per tenant close the gap; a shared version store removes it. Pairing codes
are the same story as `TenantRatesVersion`: server-local, with no shared source
([PRICE-SCREENS.md](../price-screens/PRICE-SCREENS.md) § Traps).

---

## The Multi-Server Problem

Every bus holds state in process memory. When a load balancer distributes traffic across
two or more application instances, publishes and subscribers can land on different servers:

```
Client A ──SSE──► Server 1 (subscribed in memory)
Client B ──POST──► Server 2 (publishes in its own memory)
                   ↑ Server 1 never sees this → Client A receives nothing
```

**Silent miss** — no error, no warning, just missing real-time events. Affects only
multi-instance deployments; single-server deployments are unaffected.

---

## Scaling Strategies

### Strategy 1 — Sticky Sessions (No Code Change)

The load balancer pins each client by IP or cookie to the same backend instance,
preserving in-process bus correctness for both buses.

**Nginx `ip_hash` example:**

```nginx
upstream kuyumsmart {
    ip_hash;
    server backend1:5122;
    server backend2:5122;
}
```

**Trade-offs:**

- Zero code change; works immediately.
- SSE streams drop on server restart/crash; `EventSource` auto-reconnects and the
  SSE endpoint replays `initial-state` so clients recover within seconds.
- Not robust under NAT IP changes (uncommon but possible on mobile).
- Not suitable for HA deployments where instances are frequently recycled.

---

### Strategy 2 — Redis Pub/Sub (Recommended for Multi-Instance / HA)

Replace each in-process bus with a Redis-backed variant implementing the same interface.
The registration in `Infrastructure/DependencyInjection.cs` switches to the Redis
variants; everything else stays the same.

**Channel naming conventions:**

```
qrscan:{scanId}      e.g. qrscan:42
notification:{userId}  e.g. notification:7
```

Each server subscribes to its Redis channels locally and bridges incoming messages to a
local `Channel<T>`, which the SSE endpoints already consume.

**Key characteristics:**

- Redis Pub/Sub is fire-and-forget (no persistence). If a subscriber disconnects
  mid-delivery, that event is lost. Acceptable for both buses: `EventSource`
  auto-reconnects and the SSE endpoints deliver `initial-state` on reconnect.
- For typical load the Redis channel traffic is negligible.
- NuGet: `StackExchange.Redis`; registered as `IConnectionMultiplexer` singleton.

---

## Scaling Decision Matrix

| Deployment Phase | Recommended Strategy                               |
| ---------------- | -------------------------------------------------- |
| Single server    | In-process `Channel`-based buses (**current**)     |
| ≤ 3 servers      | Sticky sessions (`ip_hash`) + in-process buses     |
| > 3 servers / HA | Redis Pub/Sub (swap every bus's implementation) |

Redis Pub/Sub is the correct long-term architecture. Both bus interfaces make the swap
a one-class-per-bus Infrastructure change with no ripple effect to other layers.

---

## Shutdown

**Every stream ends on `IHostApplicationLifetime.ApplicationStopping`.** An SSE request never finishes
on its own, and the host waits for open requests before it stops, so a stream not linked to that token
holds every restart and deploy for the full shutdown timeout. `StreamShutdownMiddleware` links it once,
for every request that asks for `text/event-stream` — which every `EventSource` sends — by replacing
`HttpContext.RequestAborted` with the linked token, so the endpoint's own `CancellationToken` and the
stream it returns both end with the server. A new stream needs nothing; every other request keeps
draining at shutdown.

---

## Observability & Logging

SSE connections are **long-lived by design** — a healthy idle stream stays open for hours
until the browser tab closes. This breaks the usual request-logging assumptions in two ways,
both handled deliberately:

**1. Serilog request-completion line is demoted to `Debug` for SSE.**
Serilog's `RequestLoggingMiddleware` measures `Elapsed` as the full request lifetime, which it
logs only when the request *completes* — i.e. when the SSE connection closes. At `Information`
level this made a normal multi-hour stream look like a multi-hour "slow request" (e.g.
`responded 200 in 33621060 ms`) and poisoned any request-duration metric built on the completion
event. `ObservabilityExtensions.UseObservabilityRequestLogging` detects SSE responses by the
`text/event-stream` content-type (not by hardcoded path, so every current and future SSE endpoint
is covered) and returns `LogEventLevel.Debug` for them. 5xx / exception responses still elevate
to `Error`.

**2. The shared SSE pump emits honest open/close logs.**
`ServerSentEventStream.Stream` (the single pump both buses share) logs at `Debug` when a connection
opens and when it closes, the close line carrying the real connection lifetime
(`SSE connection closed: {StreamName} (lasted {DurationSeconds} s)`). Duration is measured with a
monotonic `Stopwatch`, not wall-clock. `StreamName` distinguishes the endpoints (`notifications`,
`qr-scan`). Identity fields (`UserId`, `TenantId`, `UserName`) are attached automatically by the
ambient Serilog log context (`LogContextMiddleware`). The price-screen loop writes the same pair itself,
named `price-screen {ScreenId}` — a TV carries no user.

Both signals sit at `Debug`: a connection that lived for hours is normal and not worth
`Information`-level noise. **Raise the Debug threshold when diagnosing:**

- **Reconnect storms** — many short-lived open/close pairs for one user point to a frontend
  `EventSource` reconnect loop.
- **Subscription leaks** — opens without matching closes suggest a reader was never released.

> Note: the `PerformanceBehaviour` "Long Running Request" warning (>500 ms) never fires for SSE.
> It is a MediatR pipeline behavior and only times the initial-state query (`GetNotificationsQuery`
> / `GetQrScanLiveQuery`), which returns in milliseconds. The streaming phase runs *after* the
> handler returns its `IResult`, entirely outside the MediatR pipeline.
