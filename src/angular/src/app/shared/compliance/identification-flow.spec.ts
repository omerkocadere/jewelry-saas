import { HttpErrorResponse } from '@angular/common/http';
import { describe, expect, it } from 'vitest';
import type { IdentificationDemand } from './identification';
import { IdentificationFlow } from './identification-flow';

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 400_000,
  reason: 'Amount',
  linked: [],
};

const refusal = (code: string, identification?: IdentificationDemand) =>
  new HttpErrorResponse({ status: 409, error: { code, identification } });

const NOTHING = { identityVerificationId: null, linkedAnswer: null };

describe('IdentificationFlow', () => {
  it('opens the identity dialog on a required identification, and says the refusal was its own', () => {
    const flow = new IdentificationFlow();

    expect(flow.take(refusal('Identification.Required', DEMAND))).toBe(true);

    expect(flow.ask()).toEqual({ kind: 'identify', demand: DEMAND });
  });

  it('opens the linked question on a linked-transaction demand', () => {
    const flow = new IdentificationFlow();

    flow.take(refusal('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' }));

    expect(flow.ask()?.kind).toBe('linked');
  });

  it('leaves every other refusal to the caller', () => {
    const flow = new IdentificationFlow();

    expect(flow.take(refusal('Sale.Price.BelowCostNeedsConfirmation'))).toBe(false);
    expect(flow.take(new Error('offline'))).toBe(false);

    expect(flow.ask()).toBeNull();
  });

  it('sends nothing before anything was answered', () => {
    expect(new IdentificationFlow().extrasFor(7)).toEqual(NOTHING);
  });

  it('carries the verification for the customer it was taken for, every time it is asked', () => {
    const flow = new IdentificationFlow();
    flow.take(refusal('Identification.Required', DEMAND));

    flow.identified(77, 7);

    expect(flow.ask()).toBeNull();
    // Read twice: the below-cost question resends the fiş, and must not ask for the identity again.
    expect(flow.extrasFor(7)).toEqual({ identityVerificationId: 77, linkedAnswer: null });
    expect(flow.extrasFor(7)).toEqual({ identityVerificationId: 77, linkedAnswer: null });
  });

  it('drops the verification when the customer changes — it is that card’s', () => {
    const flow = new IdentificationFlow();
    flow.identified(77, 7);

    expect(flow.extrasFor(8)).toEqual(NOTHING);
    expect(flow.extrasFor(null)).toEqual(NOTHING);
  });

  it('does not hand a customer’s verification to the next one answering', () => {
    const flow = new IdentificationFlow();
    flow.identified(77, 7);

    flow.answerLinked('NotLinked', 8);

    expect(flow.extrasFor(8)).toEqual({ identityVerificationId: null, linkedAnswer: 'NotLinked' });
    expect(flow.extrasFor(7)).toEqual(NOTHING);
  });

  it('lets "not linked" go through with the answer and no verification', () => {
    const flow = new IdentificationFlow();
    flow.take(refusal('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' }));

    const resend = flow.answerLinked('NotLinked', 7);

    expect(resend).toBe(true);
    expect(flow.ask()).toBeNull();
    expect(flow.extrasFor(7)).toEqual({ identityVerificationId: null, linkedAnswer: 'NotLinked' });
  });

  it('leads "linked" on to the identity dialog instead of resending', () => {
    const flow = new IdentificationFlow();
    flow.take(refusal('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' }));

    const resend = flow.answerLinked('Linked', 7);

    expect(resend).toBe(false);
    expect(flow.ask()).toEqual({ kind: 'identify', demand: { ...DEMAND, reason: 'Linked' } });
    expect(flow.extrasFor(7).linkedAnswer).toBe('Linked');
  });

  it('keeps the linked answer beside the verification that follows it', () => {
    const flow = new IdentificationFlow();
    flow.answerLinked('Linked', 7);

    flow.identified(77, 7);

    expect(flow.extrasFor(7)).toEqual({ identityVerificationId: 77, linkedAnswer: 'Linked' });
  });

  it('forgets the linked answer when the basket changes, and keeps the verification', () => {
    // "Not linked" was the answer to a question about this basket's sum. Changed, the question is another one — and an
    // answer left over would let it through unasked, as a record of something nobody was asked.
    const flow = new IdentificationFlow();
    flow.answerLinked('NotLinked', 7);
    flow.identified(77, 7);

    flow.forgetAnswer();

    expect(flow.extrasFor(7)).toEqual({ identityVerificationId: 77, linkedAnswer: null });
  });

  it('closes the dialog without an answer and keeps what was already taken', () => {
    const flow = new IdentificationFlow();
    flow.identified(77, 7);
    flow.take(refusal('Identification.Required', DEMAND));

    flow.dismiss();

    expect(flow.ask()).toBeNull();
    expect(flow.extrasFor(7).identityVerificationId).toBe(77);
  });

  it('forgets everything once the document is done', () => {
    const flow = new IdentificationFlow();
    flow.identified(77, 7);
    flow.take(refusal('Identification.Required', DEMAND));

    flow.reset();

    expect(flow.ask()).toBeNull();
    expect(flow.extrasFor(7)).toEqual(NOTHING);
  });
});
