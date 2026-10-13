import { Component, input, output } from '@angular/core';
import type { LinkedAnswer } from '@core/api/models';
import type { IdentificationFlow } from '../identification-flow';
import { IdentityDialog } from '../identity-dialog/identity-dialog';
import { LinkedQuestionDialog } from '../linked-question-dialog/linked-question-dialog';

/**
 * The dialog an identification demand opens — the linked-transaction question, or the customer's identity — for the
 * screen whose {@link IdentificationFlow} took the server's refusal. A sibling of that screen's own dialog, never
 * inside it: it opens over it and is answered before it.
 *
 * <p>The identity is not asked without a customer: the server says so itself then, and the screen's customer box
 * already points at what is missing.</p>
 */
@Component({
  selector: 'app-identification-prompt',
  imports: [IdentityDialog, LinkedQuestionDialog],
  template: `
    @if (flow().ask(); as ask) {
      @if (ask.kind === 'linked') {
        <app-linked-question-dialog
          [visible]="true"
          (visibleChange)="!$event && flow().dismiss()"
          [demand]="ask.demand"
          [busy]="busy()"
          (answered)="onLinkedAnswer($event)"
        />
      } @else if (counterpartyId(); as customerId) {
        <app-identity-dialog
          [visible]="true"
          (visibleChange)="!$event && flow().dismiss()"
          [counterpartyId]="customerId"
          [demand]="ask.demand"
          (recorded)="onIdentified($event)"
        />
      }
    }
  `,
})
export class IdentificationPrompt {
  readonly flow = input.required<IdentificationFlow>();

  /** The customer the transaction names, if it names one. */
  readonly counterpartyId = input.required<number | null>();

  /** True while the resend is in flight: the linked question's answers are locked. */
  readonly busy = input(false);

  /** The counter answered, and the same command can go again with what the flow now holds. */
  readonly answered = output<void>();

  protected onLinkedAnswer(answer: LinkedAnswer): void {
    if (this.flow().answerLinked(answer, this.counterpartyId())) this.answered.emit();
  }

  protected onIdentified(verificationId: number): void {
    this.flow().identified(verificationId, this.counterpartyId());
    this.answered.emit();
  }
}
