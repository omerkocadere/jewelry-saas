# SSE Scaling Reference — QR Inventory Scan

## Overview

The QR scan real-time push uses Server-Sent Events (SSE). The backend abstraction point is
`IQrScanEventBus` (`Application/Common/Interfaces/Services/`), backed by an Infrastructure
implementation. **Only the Infrastructure class ever changes** when scaling strategies are
swapped — the API layer, Application layer, and frontend remain untouched.

---

## Current Architecture: In-Process Channel Bus

The active implementation is `QrScanEventBus` in `Infrastructure/Services/`, backed by
`System.Threading.Channels`. Each SSE client subscribes to a bounded channel keyed by
scan session ID. Command handlers publish directly to the bus; connected clients receive
events instantly with **zero database polling**.

```
Client A ──SSE──► Server 1 (QrScanEventBus in memory)
                  ▲  Publish(scanId, event)
Client B ──POST──►┘  RegisterQrScanItemCommandHandler
```

**This is the correct approach for a single application instance.** It is fast, simple,
and has no external dependencies.

### IQrScanEventBus contract

| Method                        | Responsibility                                                            |
| ----------------------------- | ------------------------------------------------------------------------- |
| `Subscribe(scanId)`           | Returns a `ChannelReader<QrScanBusEvent>` for the SSE endpoint to consume |
| `Publish(scanId, event)`      | Writes an event to all subscribed readers for that scan                   |
| `Unsubscribe(scanId, reader)` | Releases a reader; implementation cleans up if no readers remain          |
| `Close(scanId)`               | Sends a terminal sentinel event and completes all channels for that scan  |

---

## The Multi-Server Problem

When a load balancer distributes traffic across two or more application instances, the
in-process bus is invisible across instances:

```
Client A ──SSE──► Server 1 (subscribed to channel #42 in memory)
Client B ──POST──► Server 2 (publishes to channel #42 in its own memory)
                   ↑ Server 1 never sees this publish → Client A receives nothing
```

**Silent miss** — no error, no warning, just missing real-time events. Affects only
multi-instance deployments; single-server deployments are unaffected.

---

## Scaling Strategies

### Strategy 1 — Sticky Sessions (No Code Change)

The load balancer pins each client by IP or cookie to the same backend instance,
preserving in-process bus correctness.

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

Replace `QrScanEventBus` with a Redis-backed `RedisQrScanEventBus` implementing the same
`IQrScanEventBus` interface. The registration in `Infrastructure/DependencyInjection.cs`
switches to the Redis variant; everything else stays the same.

**Channel naming convention:**

```
qrscan:{scanId}    e.g. qrscan:42
```

Each server subscribes to its Redis channel locally and bridges incoming messages to a
local `Channel<QrScanBusEvent>`, which the SSE endpoint already consumes.

**Key characteristics:**

- Redis Pub/Sub is fire-and-forget (no persistence). If a subscriber disconnects
  mid-delivery, that event is lost. Acceptable here: `EventSource` auto-reconnects and
  the SSE endpoint delivers `initial-state` on reconnect.
- For typical load (100 tenants × ~2 users × 5-min sessions) the Redis channel traffic
  is negligible.
- NuGet: `StackExchange.Redis`; registered as `IConnectionMultiplexer` singleton.

---

## Scaling Decision Matrix

| Deployment Phase | Recommended Strategy                         |
| ---------------- | -------------------------------------------- |
| Single server    | In-process `Channel`-based bus (**current**) |
| ≤ 3 servers      | Sticky sessions (`ip_hash`) + in-process bus |
| > 3 servers / HA | Redis Pub/Sub (`IQrScanEventBus` swap)       |

Redis Pub/Sub is the correct long-term architecture. The `IQrScanEventBus` abstraction
makes it a one-class Infrastructure swap with no ripple effect to other layers.
