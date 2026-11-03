import { convertToParamMap } from '@angular/router';
import { describe, expect, it } from 'vitest';
import {
  noParcelFilters,
  parcelQuery,
  parcelsFromAddress,
  parcelsToAddress,
} from './dhl-parcel-query';

describe('parcelQuery', () => {
  it('asks the waiting list with nothing else when nothing is set', () => {
    expect(parcelQuery('waiting', noParcelFilters())).toEqual({
      Waiting: true,
      SearchTerm: undefined,
      Steps: undefined,
      WaitReasons: undefined,
      City: undefined,
      HasDoorAmount: undefined,
    });
  });

  it('turns every filter into its parameter', () => {
    const asked = parcelQuery('waiting', {
      ...noParcelFilters(),
      search: '  hande ',
      step: 'Undelivered',
      waitReason: 'UntiedByHand',
      period: 'custom',
      from: new Date(2026, 9, 26),
      to: new Date(2026, 10, 2),
      city: 'Afyonkarahisar',
      door: 'no',
    });

    expect(asked).toEqual({
      Waiting: true,
      SearchTerm: 'hande',
      Steps: ['Undelivered'],
      WaitReasons: ['UntiedByHand'],
      From: '2026-10-26',
      To: '2026-11-02',
      City: 'Afyonkarahisar',
      HasDoorAmount: false,
    });
  });

  // A tied parcel waits for nothing: why it waited is no question to ask of the tied list.
  it('asks the tied list without a wait reason', () => {
    const asked = parcelQuery('tied', { ...noParcelFilters(), waitReason: 'NoOrder', door: 'yes' });

    expect(asked.Waiting).toBe(false);
    expect(asked.WaitReasons).toBeUndefined();
    expect(asked.HasDoorAmount).toBe(true);
  });
});

describe('the address', () => {
  it('reads back what it wrote', () => {
    const filters = {
      ...noParcelFilters(),
      search: 'mert',
      step: 'ComingBack' as const,
      waitReason: 'OrderHasParcel' as const,
      period: 'custom' as const,
      from: new Date(2026, 9, 1),
      to: new Date(2026, 10, 2),
      city: 'Muğla',
      door: 'yes' as const,
    };
    const written = parcelsToAddress('tied', filters);

    const read = parcelsFromAddress(
      convertToParamMap(Object.fromEntries(Object.entries(written).filter(([, v]) => v !== null))),
    );

    expect(read).toEqual({ tab: 'tied', filters });
  });

  it('leaves the waiting tab and every unset filter out', () => {
    expect(
      Object.values(parcelsToAddress('waiting', noParcelFilters())).every((v) => v === null),
    ).toBe(true);
  });

  it('reads an address it does not know as the waiting list, unfiltered', () => {
    const read = parcelsFromAddress(
      convertToParamMap({ tab: 'nope', step: 'Lost', why: 'Because', door: 'maybe', period: 'x' }),
    );

    expect(read).toEqual({ tab: 'waiting', filters: noParcelFilters() });
  });
});
