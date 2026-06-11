# SSE Scaling Reference

## Overview

The system has two independent SSE buses, both following the same in-process
`System.Threading.Channels` pattern. **Only the Infrastructure class ever changes**
when scaling strategies are swapped — the API, Application, and frontend layers are
untouched in every scenario.

| Bus                    | Interface               | Key              | Event type           | Use case                          |
| ---------------------- | ----------------------- | ---------------- | -------------------- | --------------------------------- |
| `QrScanEventBus`       | `IQrScanEventBus`       | `scanId` (int)   | `QrScanBusEvent`     | Real-time QR inventory scan feed  |
| `NotificationEventBus` | `INotificationEventBus` | `userId` (int)   | `NotificationSseEvent` | Per-user notification push      |

Both buses support multiple concurrent subscribers per key (multi-tab) via
`ConcurrentDictionary<int, ImmutableArray<Channel<T>>>`.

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

## The Multi-Server Problem

Both buses hold state in process memory. When a load balancer distributes traffic across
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
| > 3 servers / HA | Redis Pub/Sub (swap both `IQrScanEventBus` and `INotificationEventBus` implementations) |

Redis Pub/Sub is the correct long-term architecture. Both bus interfaces make the swap
a one-class-per-bus Infrastructure change with no ripple effect to other layers.
