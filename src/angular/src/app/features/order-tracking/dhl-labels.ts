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
 * What a parcel's tag says of where it is: DHL's own sentence, except for a returned parcel, which is named by its step.
 * DHL writes "Geri Geliyor" both for a parcel still on its way back and for one that has reached the sender — only the
 * day the return arrived tells them apart, and the step carries it (`Returned`, read from that day) — so the sentence
 * alone makes a parcel at home read as one on the road. Every other sentence stands: it is the step's own name in DHL's
 * language, or one nothing else says. Where the room allows, the tag's hover keeps DHL's own words.
 */
export const carrierSentence = (
  t: TranslateFn,
  step: CarrierStep | null | undefined,
  sentence: string,
): string => (step === 'Returned' ? t('orderTracking.carrierStep.Returned') : sentence);

/**
 * The steps in an address — `dhl=Undelivered,ComingBack` — as the steps DHL has: a part that is none (a step DHL has no
 * more, a typo) is let go of, and a step named twice counts once, as the stages in the address do.
 */
export function carrierStepsFromAddress(value: string | null): CarrierStep[] {
  const known = (name: string): name is CarrierStep =>
    (CARRIER_STEPS as readonly string[]).includes(name);
  return [...new Set((value ?? '').split(',').filter(known))];
}

/**
 * What a closed DHL box says of the steps picked: the one's name, else how many — the names joined would be cut off by the
 * box's edge, and say less than the count does.
 */
export function carrierStepsLabel(t: TranslateFn, steps: readonly CarrierStep[]): string {
  return steps.length === 1
    ? t(`orderTracking.carrierStep.${steps[0]}`)
    : t('orderTracking.dhl.stepsPicked', { count: steps.length });
}

/**
 * What a parcel's line in an order's history says: the step's name, then DHL's own sentence as it came — once when both
 * are the same words, as they are wherever the step is named in DHL's own language ("Teslim Edilemedi").
 */
export const carrierSaid = (named: string, sentence: string): string =>
  named.toLocaleLowerCase('tr') === sentence.trim().toLocaleLowerCase('tr')
    ? named
    : [named, sentence].filter(Boolean).join(' · ');

/**
 * The tenant's calendar day an instant DHL's state was read falls on, as a date to draw with the `date` pipe: never the
 * reader's own clock, which west of Istanbul is still the day before.
 */
export const carrierDay = (at: string): Date => parseDay(tenantDayOf(at));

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
