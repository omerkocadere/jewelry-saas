import type { TranslateFn } from '@core/i18n';
import { describe, expect, it } from 'vitest';
import {
  CARRIER_STEPS,
  carrierDay,
  carrierSaid,
  carrierSentence,
  carrierStepSeverity,
  carrierStepsFromAddress,
} from './dhl-labels';

// The DHL box writes its picks in the address as `dhl=Undelivered,ComingBack`.
describe('carrierStepsFromAddress', () => {
  it('reads the steps it names, in the order written', () => {
    expect(carrierStepsFromAddress('Undelivered,ComingBack')).toEqual([
      'Undelivered',
      'ComingBack',
    ]);
    expect(carrierStepsFromAddress('Delivered')).toEqual(['Delivered']);
  });

  // A step DHL has no more is let go of, not the whole question: the rest of the link still opens on what it says.
  it('lets go of a part that is no step, and counts a step named twice once', () => {
    expect(carrierStepsFromAddress('InTransit,Lost,InTransit')).toEqual(['InTransit']);
    expect(carrierStepsFromAddress('dhl:Undelivered')).toEqual([]);
  });

  it('is no steps for an address without any', () => {
    expect(carrierStepsFromAddress(null)).toEqual([]);
    expect(carrierStepsFromAddress('')).toEqual([]);
  });
});

// The history line names the step and quotes DHL; where the step's name is DHL's own sentence, it says it once.
describe('carrierSaid', () => {
  it('says the name and then what DHL wrote', () =>
    expect(carrierSaid('Teslim Edilemedi', 'Alıcı adreste yoktu')).toBe(
      'Teslim Edilemedi · Alıcı adreste yoktu',
    ));

  it('says it once when the name is DHL’s sentence, in any case or padding', () => {
    expect(carrierSaid('Teslim Edilemedi', 'Teslim Edilemedi')).toBe('Teslim Edilemedi');
    expect(carrierSaid('Alıcı Adresine Yönlendirildi', ' ALICI ADRESİNE YÖNLENDİRİLDİ ')).toBe(
      'Alıcı Adresine Yönlendirildi',
    );
  });

  it('says the name alone when DHL wrote nothing, and nothing when neither is there', () => {
    expect(carrierSaid('Transfer Aşamasında', '')).toBe('Transfer Aşamasında');
    expect(carrierSaid('', '')).toBe('');
  });

  it('says DHL’s sentence alone for a step that has no name', () =>
    expect(carrierSaid('', 'Gümrükte Bekliyor')).toBe('Gümrükte Bekliyor'));
});

// DHL writes "Geri Geliyor" for a parcel still on its way back and for one that has reached the sender; only the day the
// return arrived tells them apart, and the step carries it. So a returned parcel is named by its step — read as it came, a
// parcel at home reads as one still on the road — and every other sentence stands: it is the step's own name in DHL's
// language, or a sentence nothing else says.
describe('carrierSentence', () => {
  const t = ((key: string) =>
    key === 'orderTracking.carrierStep.Returned' ? 'Geri döndü' : key) as TranslateFn;

  it('names a returned parcel by its step, not by DHL’s "Geri Geliyor"', () =>
    expect(carrierSentence(t, 'Returned', 'Geri Geliyor')).toBe('Geri döndü'));

  it('keeps DHL’s own sentence for a parcel still on its way back, and for every other step', () => {
    expect(carrierSentence(t, 'ComingBack', 'Geri Geliyor')).toBe('Geri Geliyor');
    expect(carrierSentence(t, 'Undelivered', 'Teslim Edilemedi')).toBe('Teslim Edilemedi');
    expect(carrierSentence(t, 'InTransit', 'Gümrükte Bekliyor')).toBe('Gümrükte Bekliyor');
  });

  it('keeps DHL’s sentence for an order that holds no step', () => {
    expect(carrierSentence(t, null, 'Geri Geliyor')).toBe('Geri Geliyor');
    expect(carrierSentence(t, undefined, 'Geri Geliyor')).toBe('Geri Geliyor');
  });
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
