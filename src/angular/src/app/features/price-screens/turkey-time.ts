import type { DatePipeConfig } from '@angular/common';

/**
 * The tenant's clock. Turkey keeps +03:00 all year, and the backend counts the tenant's day in Istanbul — so a
 * TV whose box is set to another zone must not move the board's clock, its "since" line or its nightly reload.
 */
export const TURKEY_OFFSET = '+0300';
const TURKEY_OFFSET_MS = 3 * 60 * 60_000;

/** For every DatePipe on the TV. */
export const TV_DATE_OPTIONS: DatePipeConfig = { timezone: TURKEY_OFFSET };

/** The calendar day in Turkey, as `yyyy-mm-dd`. */
export function turkeyDay(at: Date): string {
  return new Date(at.getTime() + TURKEY_OFFSET_MS).toISOString().slice(0, 10);
}

/** The next moment it is `hour`:00 in Turkey, strictly after `now`. */
export function nextTurkeyHour(now: number, hour: number): number {
  const local = new Date(now + TURKEY_OFFSET_MS);
  local.setUTCHours(hour, 0, 0, 0);
  let next = local.getTime() - TURKEY_OFFSET_MS;
  if (next <= now) next += 24 * 60 * 60_000;
  return next;
}
