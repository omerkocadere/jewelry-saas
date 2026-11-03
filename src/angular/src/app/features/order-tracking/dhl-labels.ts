import type { CarrierStep } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { parseDay, tenantDayOf } from '@shared/utils/date-range';
import type { TagSeverity } from 'primeng/types/tag';

/** DHL's steps in the order a parcel passes through them. */
export const CARRIER_STEPS: readonly CarrierStep[] = [
  'InTransit',
  'AtBranch',
  'OutForDelivery',
  'Undelivered',
  'ComingBack',
  'Delivered',
  'Returned',
];

/**
 * A DHL step's tag colour by what it asks of the tenant: a parcel that could not be handed over or is coming back is a
 * call to make (amber), a returned one is lost money (red), a delivered one is done (green), the rest are on their way.
 */
export const carrierStepSeverity = (step: CarrierStep): TagSeverity =>
  (
    ({
      InTransit: 'info',
      AtBranch: 'info',
      OutForDelivery: 'info',
      Undelivered: 'warn',
      ComingBack: 'warn',
      Delivered: 'success',
      Returned: 'danger',
    }) satisfies Record<CarrierStep, TagSeverity>
  )[step];

/**
 * What marks a status-filter value as DHL's steps rather than an order status: the one filter box carries both, so the
 * value, the address and the options all say which it is.
 */
export const DHL_STATUS_PREFIX = 'dhl:';

/** A status-filter value naming DHL's steps — `dhl:InTransit,AtBranch` — as the template string says. */
export type DhlStatusValue = `${typeof DHL_STATUS_PREFIX}${string}`;

/**
 * The steps DHL's part of the status filter offers — "Kargoda" cut finer, the way the tenant asks "who do I call
 * today": on its way or at a branch (one choice, nothing to do yet), with the courier, not delivered, coming back. The
 * two ends — delivered and returned — are the order's own statuses and stay there.
 */
export function dhlStatusOptions(t: TranslateFn): { label: string; value: DhlStatusValue }[] {
  const name = (step: CarrierStep) => t(`orderTracking.carrierStep.${step}`);
  return [
    {
      label: `${name('InTransit')} / ${name('AtBranch')}`,
      value: `${DHL_STATUS_PREFIX}InTransit,AtBranch`,
    },
    { label: name('OutForDelivery'), value: `${DHL_STATUS_PREFIX}OutForDelivery` },
    { label: name('Undelivered'), value: `${DHL_STATUS_PREFIX}Undelivered` },
    { label: name('ComingBack'), value: `${DHL_STATUS_PREFIX}ComingBack` },
  ];
}

/**
 * The steps a status-filter value asks for, or null when it is not DHL's — an order status, or an address that holds a
 * step DHL has not got (a stale link).
 */
export function carrierStepsOf(value: string): CarrierStep[] | null {
  if (!value.startsWith(DHL_STATUS_PREFIX)) return null;
  const names = value.slice(DHL_STATUS_PREFIX.length).split(',');
  const known = (name: string): name is CarrierStep =>
    (CARRIER_STEPS as readonly string[]).includes(name);
  return names.every(known) ? names : null;
}

/**
 * The tenant's calendar day an instant DHL's state was read falls on, as a date to draw with the `date` pipe: never the
 * reader's own clock, which west of Istanbul is still the day before.
 */
export const carrierDay = (at: string): Date => parseDay(tenantDayOf(at));

/**
 * The status the list asks and its box shows: a DHL step rests (is no status) while the tenant's DHL switch is off, since
 * the box has no such option then and the list would otherwise be filtered by what nobody can see or clear. An order's own
 * status never rests. The caller says `dhlOff` only when it knows — a setup not read yet is not "off", so a link keeps
 * what it says.
 */
export const restingDhlStatus = <T extends string>(status: T | null, dhlOff: boolean): T | null =>
  dhlOff && status !== null && carrierStepsOf(status) ? null : status;

/**
 * How the tag with DHL's sentence sits where it is drawn. DHL writes the sentence, so its length is not ours: it must never
 * stretch the place it sits in. On a phone (the order's head, the drawer) it wraps inside its row; on the desk's parcel
 * cell, which never wraps, it is cut short at a width and the whole sentence is the tag's `title`. Whole class names: a
 * fragment assembled at the call site never reaches the production stylesheet.
 */
export const CARRIER_TAG_PT = {
  wrap: {
    root: { class: 'max-w-full text-start whitespace-normal' },
    label: { class: 'break-words' },
  },
  truncate: { root: { class: 'max-w-64' }, label: { class: 'min-w-0 truncate' } },
} as const;
