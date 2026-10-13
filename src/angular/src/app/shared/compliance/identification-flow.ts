import { signal } from '@angular/core';
import type { LinkedAnswer } from '@core/api/models';
import { identificationAsk, type IdentificationAsk } from './identification';

/** What a command carries after the counter answered: the verification taken and the seller's linked answer. */
export interface IdentificationExtras {
  readonly identityVerificationId: number | null;
  readonly linkedAnswer: LinkedAnswer | null;
}

const NOTHING: IdentificationExtras = { identityVerificationId: null, linkedAnswer: null };

/**
 * The counter's side of an identification demand (Tedbirler Yön. md. 5): the dialog the server's refusal opens, and what
 * the resent command carries once it is answered. One per screen that sends a fiş or a cari entry.
 *
 * <p>What is held belongs to one customer. A verification is that card's — the server refuses it for any other — so
 * picking another customer drops it, and answering for one customer never hands it to the next.</p>
 *
 * <p>Reading the extras does not use them up: the below-cost question resends the same fiş, and must not ask for the
 * identity a second time. The server judges the identification first, so it is always answered before that question.</p>
 */
export class IdentificationFlow {
  private readonly held = signal<{ customerId: number | null } & IdentificationExtras>({
    customerId: null,
    ...NOTHING,
  });

  /** The dialog to show, or null. */
  readonly ask = signal<IdentificationAsk | null>(null);

  /** What the next command carries for `customerId` — nothing, once the customer changed. */
  extrasFor(customerId: number | null): IdentificationExtras {
    const { customerId: owner, ...extras } = this.held();
    return owner === customerId ? extras : NOTHING;
  }

  /** Reads a refused request. True when it asked for identification: the dialog is up, and the caller stops there. */
  take(error: unknown): boolean {
    const ask = identificationAsk(error);
    if (!ask) return false;

    this.ask.set(ask);
    return true;
  }

  /** The seller's linked answer. True when the command can go again; false when "linked" leads on to the identity. */
  answerLinked(answer: LinkedAnswer, customerId: number | null): boolean {
    this.hold(customerId, { linkedAnswer: answer });

    const ask = this.ask();
    if (answer === 'Linked' && ask) {
      this.ask.set({ kind: 'identify', demand: ask.demand });
      return false;
    }

    this.ask.set(null);
    return true;
  }

  /** An identity was recorded; the command can go again with it. */
  identified(verificationId: number, customerId: number | null): void {
    this.hold(customerId, { identityVerificationId: verificationId });
    this.ask.set(null);
  }

  /**
   * The basket (or the amount) changed: the linked answer was about another sum, and is gone. What the customer's
   * identity cost — the verification — stays; the server judges it again by card and time.
   */
  forgetAnswer(): void {
    this.held.update((held) => ({ ...held, linkedAnswer: null }));
  }

  /** The dialog was closed without an answer. What was already taken stays. */
  dismiss(): void {
    this.ask.set(null);
  }

  /** The document went through, or its form closed: nothing carries over to the next. */
  reset(): void {
    this.ask.set(null);
    this.held.set({ customerId: null, ...NOTHING });
  }

  private hold(customerId: number | null, patch: Partial<IdentificationExtras>): void {
    this.held.set({ ...this.extrasFor(customerId), customerId, ...patch });
  }
}
