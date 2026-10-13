import { DatePipe } from '@angular/common';
import { Component, input, model, output } from '@angular/core';
import type { LinkedAnswer } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import type { IdentificationDemand } from '../identification';

/**
 * "Are these transactions linked?" (MASAK SSS 44). The law sets no window; the seller answers, and the answer is kept on
 * the transaction — "not linked" lets it through, "linked" asks for the customer's identity, which is why that is the
 * primary button: it is the one that leads on.
 */
@Component({
  selector: 'app-linked-question-dialog',
  imports: [AppDialog, ButtonDirective, DatePipe, SettlementPipe],
  templateUrl: './linked-question-dialog.html',
})
export class LinkedQuestionDialog {
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly demand = input.required<IdentificationDemand>();

  /** True while the resend is in flight: both answers are locked with the rest of the dialog. */
  readonly busy = input(false);

  readonly answered = output<LinkedAnswer>();

  protected answer(answer: LinkedAnswer): void {
    if (!this.busy()) this.answered.emit(answer);
  }
}
