import type { ParamMap } from '@angular/router';
import type { CarrierStep, DhlWaitReason, ExportDhlParcelsParams } from '@core/api/models';
import { presetWindow } from '@shared/utils/date-presets';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { CARRIER_STEPS } from '../dhl-labels';

/** The Kargolar page's three tabs: the parcels waiting, the parcels tied, and the upload journal. */
export const PARCEL_TABS = ['waiting', 'tied', 'uploads'] as const;
export type ParcelTab = (typeof PARCEL_TABS)[number];

/** The ship-day periods the panel offers beside "Tümü" — the order list's. */
export const PARCEL_PERIODS = ['today', 'week', 'month', 'custom'] as const;
export type ParcelPeriod = (typeof PARCEL_PERIODS)[number];

/** Why a parcel waits, in the order the filter offers them: the common case first. */
export const WAIT_REASONS: readonly DhlWaitReason[] = [
  'NoOrder',
  'UntiedByHand',
  'OrderHasOtherNumber',
  'OrderHasParcel',
];

/** Whether DHL collects at the door: something, or nothing. */
export const DOOR_CHOICES = ['yes', 'no'] as const;
export type DoorChoice = (typeof DOOR_CHOICES)[number];

/** What the filter panel holds — every one of it in the address, so a filtered list opens in a second tab as it is. */
export interface ParcelFilters {
  /** The recipient or province, with or without marks — or digits, a tracking number's end. */
  search: string;
  step: CarrierStep | null;
  /** Read on the waiting tab only: a tied parcel waits for nothing. */
  waitReason: DhlWaitReason | null;
  /** The ship day: a period, or "Aralık" with its two ends. Null is "Tümü". */
  period: ParcelPeriod | null;
  from: Date | null;
  to: Date | null;
  /** The province as the panel names it; the server reads DHL's spellings of it. */
  city: string | null;
  door: DoorChoice | null;
}

/** No filter at all — a factory, so a cleared panel never shares an object with another. */
export const noParcelFilters = (): ParcelFilters => ({
  search: '',
  step: null,
  waitReason: null,
  period: null,
  from: null,
  to: null,
  city: null,
  door: null,
});

/**
 * What the list asks the server, without the page: the tab and the filters — the list and its Excel alike. The tab is
 * not a filter: it says which list this is, and clearing the filters keeps it.
 */
export function parcelQuery(
  tab: Exclude<ParcelTab, 'uploads'>,
  f: Partial<ParcelFilters>,
): Omit<ExportDhlParcelsParams, 'Format'> {
  return {
    Waiting: tab === 'waiting',
    SearchTerm: f.search?.trim() || undefined,
    Steps: f.step ? [f.step] : undefined,
    WaitReasons: tab === 'waiting' && f.waitReason ? [f.waitReason] : undefined,
    ...presetWindow(f.period ?? 'all', f.from, f.to),
    City: f.city ?? undefined,
    HasDoorAmount: f.door ? f.door === 'yes' : undefined,
  };
}

/** The tab and the filters an address names; anything it does not know is left out. */
export function parcelsFromAddress(query: ParamMap): { tab: ParcelTab; filters: ParcelFilters } {
  const pick = <T extends string>(key: string, known: readonly T[]): T | null => {
    const value = query.get(key);
    return value !== null && (known as readonly string[]).includes(value) ? (value as T) : null;
  };
  // A day in the address, as `formatDay` writes it; anything else is no day.
  const day = (key: string) => {
    const value = query.get(key);
    return value && /^\d{4}-\d{2}-\d{2}$/.test(value) ? parseDay(value) : null;
  };
  const period = pick('period', PARCEL_PERIODS);
  return {
    tab: pick('tab', PARCEL_TABS) ?? 'waiting',
    filters: {
      search: query.get('q') ?? '',
      step: pick('step', CARRIER_STEPS),
      waitReason: pick('why', WAIT_REASONS),
      period,
      from: period === 'custom' ? day('from') : null,
      to: period === 'custom' ? day('to') : null,
      city: query.get('city'),
      door: pick('door', DOOR_CHOICES),
    },
  };
}

/** The address for a tab and its filters: the waiting tab and every filter left unset stay out of it. */
export function parcelsToAddress(
  tab: ParcelTab,
  f: Partial<ParcelFilters>,
): Record<string, string | null> {
  return {
    tab: tab === 'waiting' ? null : tab,
    q: f.search?.trim() || null,
    step: f.step ?? null,
    why: f.waitReason ?? null,
    period: f.period ?? null,
    from: f.period === 'custom' ? (formatDay(f.from) ?? null) : null,
    to: f.period === 'custom' ? (formatDay(f.to) ?? null) : null,
    city: f.city ?? null,
    door: f.door ?? null,
  };
}
