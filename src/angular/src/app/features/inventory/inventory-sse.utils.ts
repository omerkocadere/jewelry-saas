import { ParticipantSummaryDto, QrScanItemDto, QrScanLiveDto } from '@core/api/api-client';
import { formatDistanceToNow, type Locale } from 'date-fns';

export function formatRelativeTime(
  iso: string | null | undefined,
  locale: Locale | undefined,
): string {
  if (!iso) return '';
  try {
    return formatDistanceToNow(new Date(iso), { locale, addSuffix: true });
  } catch {
    return '';
  }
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
