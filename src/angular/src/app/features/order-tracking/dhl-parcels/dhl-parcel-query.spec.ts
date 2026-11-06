import { convertToParamMap } from '@angular/router';
import { isFilterValueActive } from '@core/utils/form.utils';
import { describe, expect, it } from 'vitest';
import {
  noParcelFilters,
  parcelQuery,
  parcelSelection,
  parcelsFromAddress,
  parcelsToAddress,
} from './dhl-parcel-query';

describe('parcelQuery', () => {
  // The panel's badge and its "Temizle" count every value that is not empty — a `false` included — so an unset switch
  // must be null, never false: a list nobody has filtered must not read as filtered.
  it('holds no value at all by default, so the filter badge counts none', () => {
    expect(Object.values(noParcelFilters()).filter(isFilterValueActive)).toEqual([]);
  });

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
      steps: ['Undelivered', 'ComingBack'],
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
      Steps: ['Undelivered', 'ComingBack'],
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

  // The set-aside tab is a list of its own: asked as that, never as the waiting list — and a reason a parcel waits, or a
  // gap between its orders and DHL's door amount, are questions it has nothing to say to.
  it('asks the set-aside tab for the dismissed parcels, and the other tabs for none', () => {
    const picked = { ...noParcelFilters(), waitReason: 'NoOrder' as const, gap: true as const };

    const asked = parcelQuery('dismissed', picked);

    expect(asked.Dismissed).toBe(true);
    expect(asked.Waiting).toBeUndefined();
    expect(asked.WaitReasons).toBeUndefined();
    expect(asked.HasDoorGap).toBeUndefined();
    expect(parcelQuery('waiting', picked).Dismissed).toBeUndefined();
    expect(parcelQuery('tied', picked).Dismissed).toBeUndefined();
  });

  // A bulk "yok say" / "geri al" acts on what the list shows: the same question, in the command's own words — and never the
  // tab, which is the command's.
  it('says what a list shows in the words of a bulk command, without the tab', () => {
    const selection = parcelSelection('waiting', {
      ...noParcelFilters(),
      search: '  hande ',
      steps: ['Delivered'],
      waitReason: 'NoOrder',
      period: 'custom',
      from: new Date(2026, 9, 26),
      to: new Date(2026, 10, 2),
      city: 'Afyonkarahisar',
      door: 'no',
    });

    expect(selection).toEqual({
      searchTerm: 'hande',
      steps: ['Delivered'],
      waitReasons: ['NoOrder'],
      from: '2026-10-26',
      to: '2026-11-02',
      city: 'Afyonkarahisar',
      hasDoorAmount: false,
    });
    expect(parcelSelection('dismissed', noParcelFilters())).toEqual({});
  });

  // A waiting parcel holds no order, so it has no door gap: the question is the tied list's alone.
  it('asks only the tied list for the parcels with a door gap', () => {
    const gap = { ...noParcelFilters(), gap: true as const };

    expect(parcelQuery('tied', gap).HasDoorGap).toBe(true);
    expect(parcelQuery('tied', noParcelFilters()).HasDoorGap).toBeUndefined();
    expect(parcelQuery('waiting', gap).HasDoorGap).toBeUndefined();
  });
});

describe('the address', () => {
  it('reads back what it wrote', () => {
    const filters = {
      ...noParcelFilters(),
      search: 'mert',
      steps: ['ComingBack', 'Undelivered'] as ('ComingBack' | 'Undelivered')[],
      waitReason: 'OrderHasParcel' as const,
      period: 'custom' as const,
      from: new Date(2026, 9, 1),
      to: new Date(2026, 10, 2),
      city: 'Muğla',
      door: 'yes' as const,
      gap: true as const,
    };
    const written = parcelsToAddress('tied', filters);

    const read = parcelsFromAddress(
      convertToParamMap(Object.fromEntries(Object.entries(written).filter(([, v]) => v !== null))),
    );

    expect(read).toEqual({ tab: 'tied', filters });
  });

  // The box took one step before it took several: `step=Undelivered` is a list of one, and a link kept from then still opens.
  it('opens a link written when the box took one step, and keeps the order of several', () => {
    const steps = (value: string) =>
      parcelsFromAddress(convertToParamMap({ step: value })).filters.steps;

    expect(steps('Undelivered')).toEqual(['Undelivered']);
    expect(steps('ComingBack,Undelivered')).toEqual(['ComingBack', 'Undelivered']);
    expect(steps('Lost,Undelivered')).toEqual(['Undelivered']);
  });

  it('opens the set-aside tab from its address, and writes it back', () => {
    expect(parcelsFromAddress(convertToParamMap({ tab: 'dismissed' })).tab).toBe('dismissed');
    expect(parcelsToAddress('dismissed', noParcelFilters())['tab']).toBe('dismissed');
  });

  it('leaves the waiting tab and every unset filter out', () => {
    expect(
      Object.values(parcelsToAddress('waiting', noParcelFilters())).every((v) => v === null),
    ).toBe(true);
  });

  it('reads an address it does not know as the waiting list, unfiltered', () => {
    const read = parcelsFromAddress(
      convertToParamMap({
        tab: 'nope',
        step: 'Lost',
        why: 'Because',
        door: 'maybe',
        gap: 'maybe',
        period: 'x',
      }),
    );

    expect(read).toEqual({ tab: 'waiting', filters: noParcelFilters() });
  });
});
