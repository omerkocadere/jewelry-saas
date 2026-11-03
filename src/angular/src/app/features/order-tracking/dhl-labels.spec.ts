import { describe, expect, it } from 'vitest';
import {
  CARRIER_STEPS,
  carrierDay,
  carrierStepSeverity,
  carrierStepsOf,
  DHL_STATUS_PREFIX,
  dhlStatusOptions,
  restingDhlStatus,
} from './dhl-labels';

// The key stands for itself, so what the filter offers is read off the options as they are.
const t = (key: string) => key.split('.').at(-1)!;

describe('carrierStepsOf', () => {
  // "Yolda / Şubede" is one choice that asks for two of DHL's steps.
  it('reads a dhl: value as the steps it names', () => {
    expect(carrierStepsOf('dhl:InTransit,AtBranch')).toEqual(['InTransit', 'AtBranch']);
    expect(carrierStepsOf('dhl:Undelivered')).toEqual(['Undelivered']);
  });

  // A plain status is the order's own state, not one of DHL's steps; an address that holds a step DHL has no more is no filter.
  it('is null for an order status, and for a value holding a step DHL does not have', () => {
    expect(carrierStepsOf('Shipped')).toBeNull();
    expect(carrierStepsOf('dhl:')).toBeNull();
    expect(carrierStepsOf('dhl:InTransit,Lost')).toBeNull();
  });
});

describe('dhlStatusOptions', () => {
  it('offers DHL’s steps as four choices, the first of them two steps', () => {
    const options = dhlStatusOptions(t);

    expect(options.map((o) => o.value)).toEqual([
      'dhl:InTransit,AtBranch',
      'dhl:OutForDelivery',
      'dhl:Undelivered',
      'dhl:ComingBack',
    ]);
    expect(options.map((o) => o.label)).toEqual([
      'InTransit / AtBranch',
      'OutForDelivery',
      'Undelivered',
      'ComingBack',
    ]);
    expect(options.every((o) => o.value.startsWith(DHL_STATUS_PREFIX))).toBe(true);
  });

  it('only offers steps the client knows', () =>
    expect(dhlStatusOptions(t).flatMap((o) => carrierStepsOf(o.value) ?? [])).toSatisfy(
      (steps: string[]) => steps.every((s) => (CARRIER_STEPS as readonly string[]).includes(s)),
    ));
});

// Colour by what the step asks of the tenant: a parcel that came back wrong is amber, a returned one red, delivered green.
describe('carrierStepSeverity', () => {
  it('warns on a parcel that was not delivered or is coming back, and says danger for a return', () => {
    expect(carrierStepSeverity('Undelivered')).toBe('warn');
    expect(carrierStepSeverity('ComingBack')).toBe('warn');
    expect(carrierStepSeverity('Returned')).toBe('danger');
    expect(carrierStepSeverity('Delivered')).toBe('success');
    for (const step of ['InTransit', 'AtBranch', 'OutForDelivery'] as const)
      expect(carrierStepSeverity(step), step).toBe('info');
  });

  it('gives every step a colour', () =>
    expect(CARRIER_STEPS.every((step) => !!carrierStepSeverity(step))).toBe(true));
});

// DHL's day is the tenant's: a read at 23:30 UTC on the 29th is already the 30th in Istanbul.
describe('carrierDay', () => {
  it('is the tenant’s calendar day of the moment DHL was read', () => {
    const day = carrierDay('2026-10-29T23:30:00Z');

    expect([day.getFullYear(), day.getMonth() + 1, day.getDate()]).toEqual([2026, 10, 30]);
  });
});

// The tenant's DHL switch is off: the filter's DHL group is gone from the box, so a step left in the address or the draft
// asks nothing — the box and the question read this one rule.
describe('restingDhlStatus', () => {
  it('reads a DHL step as no status while the switch is off, and keeps it otherwise', () => {
    expect(restingDhlStatus('dhl:InTransit,AtBranch', true)).toBeNull();
    expect(restingDhlStatus('dhl:InTransit,AtBranch', false)).toBe('dhl:InTransit,AtBranch');
  });

  it('never touches an order status or no status', () => {
    expect(restingDhlStatus('Shipped', true)).toBe('Shipped');
    expect(restingDhlStatus(null, true)).toBeNull();
  });
});
