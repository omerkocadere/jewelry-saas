# SSE Heartbeat for QR Scan Stream

**Date:** 2026-05-30  
**Branch:** `feature/qr-inventory-scan-and-statechanged`

---

## Problem

IIS + ARR (Application Request Routing) kills idle HTTP connections after ~2 minutes by default (`requestTimeout`). The QR scan SSE stream blocks indefinitely on `reader.WaitToReadAsync(ct)` when no scan events arrive, triggering this timeout. The browser's `EventSource` auto-reconnects, but each reconnect re-runs `GetQrScanLiveQuery` (DB round-trip) and opens a brief race window where a real event could be missed.

In the dev environment, Cloudflare Tunnel adds a 100-second idle HTTP/2 timeout — the same root cause.

---

## Solution

Send a lightweight `ping` event every 30 seconds when no real scan event arrives. This resets the proxy's idle timer, keeping the connection alive indefinitely without changing any application semantics.

The 30-second interval is safe under all known proxy constraints:
- IIS ARR: 120 s default
- Cloudflare Tunnel / Cloudflare proxy: 100 s HTTP/2 idle, 90 s HTTP/1.1
- Nginx: 60 s default proxy read timeout

---

## Changes

### `Application/Common/SseEventTypes.cs`

Add one constant:

```csharp
/// <summary>Keepalive heartbeat — sent every 30 s when no real event is pending. Clients should ignore it.</summary>
public const string Ping = "ping";
```

### `Api/Endpoints/InventoryStocks.cs` — `GetEventStream`

Replace the current `WaitToReadAsync(ct)` loop (which blocks forever with no timeout) with a `CancellationTokenSource.CreateLinkedTokenSource` + `CancelAfter(30s)` pattern:

```csharp
private static async IAsyncEnumerable<SseItem<string>> GetEventStream(
    string initialJson,
    ChannelReader<QrScanBusEvent> reader,
    IQrScanEventBus eventBus,
    int id,
    [EnumeratorCancellation] CancellationToken ct)
{
    yield return new SseItem<string>(initialJson, eventType: SseEventTypes.InitialState);

    try
    {
        while (true)
        {
            using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            pingCts.CancelAfter(TimeSpan.FromSeconds(30));

            bool canRead;
            try
            {
                canRead = await reader.WaitToReadAsync(pingCts.Token);
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) break; // client disconnected
                // 30-second timer fired — send keepalive ping
                yield return new SseItem<string>(string.Empty, eventType: SseEventTypes.Ping);
                continue;
            }

            if (!canRead) break; // channel completed (scan session ended)

            while (reader.TryRead(out var evt))
                yield return new SseItem<string>(evt.Data, eventType: evt.EventType);
        }
    }
    finally
    {
        eventBus.Unsubscribe(id, reader);
    }
}
```

**Why linked CTS over `Task.WhenAny`:** Only one `WaitToReadAsync` call is ever in flight at a time — no floating tasks, no double-await concerns. The linked CTS is cancelled by either the 30-second timer or the outer `ct`; the catch disambiguates which.

### Frontend `qr-scan.ts`

**No changes required.** The browser's `EventSource` API silently discards named events (`event: ping`) for which no `addEventListener` listener is registered. `ping` events are already a no-op on the frontend without any code.

---

## Non-Goals

- IIS `web.config` / ARR settings (response buffering, `requestTimeout`) — handled separately by the operator.
- Reconnect state recovery — existing `initial-state` on reconnect is sufficient.

---

## Testing

1. Start the QR scan SSE stream.
2. Leave idle for > 30 seconds and verify `event: ping` appears in the browser DevTools network tab.
3. Leave idle for > 2 minutes and verify the connection is **not** dropped.
4. Scan a product — verify `scan-item` still arrives correctly.
5. Finalize or cancel — verify `status-changed` still triggers navigation.
