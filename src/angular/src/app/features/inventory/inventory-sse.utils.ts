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
  return {
    ...d,
    scannedUniqueProducts: item.isDuplicate ? d.scannedUniqueProducts : d.scannedUniqueProducts + 1,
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
