import type { ParticipantSummaryDto, QrScanItemDto, QrScanLiveDto } from '@core/api/models';
import { openSseStream, parseSseData } from '@core/utils/sse.utils';

/** The three data events of the QR-scan live stream. A malformed frame is dropped before it here. */
interface QrScanStreamHandlers {
  initialState: (data: QrScanLiveDto) => void;
  scanItem: (item: QrScanItemDto) => void;
  participantJoined: (participant: ParticipantSummaryDto) => void;
}

/**
 * Opens the QR-scan live stream and wires its three data events.
 *
 * Both the scanner and the report screen watch this same endpoint with the same credentials and the
 * same three payloads — written out twice, the route template was the part that would have gone
 * stale in silence. `status-changed` is deliberately *not* handled here: the scanner navigates on it
 * and the report reloads its resource, so each adds that listener to the returned source itself.
 *
 * The caller owns the returned EventSource and must `close()` it on destroy.
 */
export function openQrScanStream(scanId: number, handlers: QrScanStreamHandlers): EventSource {
  const es = openSseStream(`/api/InventoryStocks/qr/${scanId}/events`);

  es.addEventListener('initial-state', (e: MessageEvent<string>) => {
    const data = parseSseData<QrScanLiveDto>(e);
    if (data) handlers.initialState(data);
  });

  es.addEventListener('scan-item', (e: MessageEvent<string>) => {
    const item = parseSseData<QrScanItemDto>(e);
    if (item) handlers.scanItem(item);
  });

  es.addEventListener('participant-joined', (e: MessageEvent<string>) => {
    const participant = parseSseData<ParticipantSummaryDto>(e);
    if (participant) handlers.participantJoined(participant);
  });

  // EventSource auto-reconnects on transient errors — no manual action needed.
  es.onerror = () => undefined;

  return es;
}

export function applyQrScanItem(
  d: QrScanLiveDto | null,
  item: QrScanItemDto,
): QrScanLiveDto | null {
  if (!d) return d;
  const participants = d.participants.map((p) =>
    p.userId === item.scannedByUserId
      ? { ...p, scansCount: p.scansCount + 1, lastScanAt: item.scannedAt }
      : p,
  );
  // Progress tracks in-scope products only. A duplicate (already counted) or a surplus read
  // (outside the scan's store/category scope — no Stock baseline row) must not advance it, so the
  // bar never exceeds totalProducts. Surplus reads are still recorded server-side (they surface as
  // Surplus at finalize) and shown in the live feed with a badge.
  const countsTowardProgress = !item.isDuplicate && !item.isSurplus;
  return {
    ...d,
    scannedUniqueProducts: countsTowardProgress
      ? d.scannedUniqueProducts + 1
      : d.scannedUniqueProducts,
    participants,
  };
}

export function applyParticipantJoined(
  d: QrScanLiveDto | null,
  participant: ParticipantSummaryDto,
): QrScanLiveDto | null {
  if (!d) return d;
  if (d.participants.some((p) => p.userId === participant.userId)) return d;
  return { ...d, participants: [...d.participants, participant] };
}
