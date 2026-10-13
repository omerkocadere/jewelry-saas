import { HttpErrorResponse } from '@angular/common/http';
import { describe, expect, it } from 'vitest';
import { identificationAsk, type IdentificationDemand } from './identification';

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 400_000,
  reason: 'Amount',
  linked: [],
};

const refusal = (code: string, identification?: IdentificationDemand) =>
  new HttpErrorResponse({ status: 409, error: { code, identification } });

describe('identificationAsk', () => {
  it('reads a required identification as "identify"', () => {
    expect(identificationAsk(refusal('Identification.Required', DEMAND))).toEqual({
      kind: 'identify',
      demand: DEMAND,
    });
  });

  it('reads an unusable verification as "identify" again', () => {
    expect(identificationAsk(refusal('Identification.VerificationUnusable', DEMAND))?.kind).toBe(
      'identify',
    );
  });

  it('reads the linked-transaction question as "linked"', () => {
    const linked: IdentificationDemand = { ...DEMAND, reason: 'Linked' };

    expect(identificationAsk(refusal('Identification.LinkedQuestion', linked))).toEqual({
      kind: 'linked',
      demand: linked,
    });
  });

  it('is null for any other refusal, with or without a demand', () => {
    expect(identificationAsk(refusal('Approval.Required'))).toBeNull();
    expect(identificationAsk(refusal('Sale.Price.BelowCostNeedsConfirmation'))).toBeNull();
    // The right code with nothing to draw it from is not something the counter can act on.
    expect(identificationAsk(refusal('Identification.Required'))).toBeNull();
    expect(identificationAsk(new Error('offline'))).toBeNull();
  });
});
