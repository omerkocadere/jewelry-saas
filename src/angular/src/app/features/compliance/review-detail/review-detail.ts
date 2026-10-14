import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { ComplianceService } from '@core/api/compliance/compliance.service';
import type { FreezeListMatchDecision } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { LoadError, PageHeader } from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { SelectButton } from 'primeng/selectbutton';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import {
  KIND_LABEL,
  SECTION_LABEL,
  STATUS_LABEL,
  STATUS_SEVERITY,
} from '@shared/compliance/compliance-labels';

interface DecisionModel {
  decision: FreezeListMatchDecision | null;
  reason: string;
}

/**
 * One review: the store's card beside the list's entry, and the owner's decision. Once decided it shows who
 * decided and why, and — for "same person" — what the owner now has to do outside the platform.
 *
 * <p>Phone first: the card and the entry stack, the decision is a form under them with its button stuck to the
 * bottom of the screen, and they sit side by side only where there is room.</p>
 */
@Component({
  selector: 'app-review-detail',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    LoadError,
    Message,
    PageHeader,
    SelectButton,
    SIGNAL_FORM,
    Skeleton,
    Tag,
    Textarea,
  ],
  templateUrl: './review-detail.html',
})
export class ReviewDetail {
  private readonly api = inject(ComplianceService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  readonly id = input.required({ transform: numberAttribute });

  protected readonly sectionLabel = SECTION_LABEL;
  protected readonly kindLabel = KIND_LABEL;
  protected readonly statusLabel = STATUS_LABEL;
  protected readonly statusSeverity = STATUS_SEVERITY;

  // Suppressed: a failure is drawn on the page.
  protected readonly matchResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.api.getFreezeListMatch(params, suppressErrors()),
  });

  protected readonly match = valueOr(this.matchResource, null);

  /** The server's own sentence when it has one — a refused session is told why it may not read this. */
  protected readonly loadError = computed(() =>
    problemMessage(this.matchResource.error(), this.t('compliance.loadError')),
  );

  protected readonly decisionOptions = computed(() =>
    labelledOptions<FreezeListMatchDecision>(
      this.t,
      ['FalsePositive', 'Confirmed'],
      'compliance.decide',
    ),
  );

  /** A new review starts from a blank decision — the component is reused when the route's id changes. */
  private readonly draft = linkedSignal<number, DecisionModel>({
    source: this.id,
    computation: () => ({ decision: null, reason: '' }),
  });

  protected readonly decisionForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.decision);
      // Mirrors `DecideFreezeListMatchCommandValidator`: a reason when the answer is "somebody else".
      requiredWhen(path.reason, () => this.draft().decision === 'FalsePositive', 'required');
    },
    {
      submission: {
        action: async (field) => {
          const { decision, reason } = this.draft();
          const id = this.id();

          // "Same person" cannot be taken back and starts the owner's own duties: asked once more, in the app's dialog.
          if (decision === 'Confirmed') {
            this.confirmSamePerson(id, reason.trim() || null);
            return undefined;
          }

          const failure = await submitToApi(field, (o) =>
            this.api.decideFreezeListMatch(
              id,
              { id, decision: decision!, reason: reason.trim() || null },
              o,
            ),
          );
          if (failure) return failure;

          await this.showDecided(id);
          return undefined;
        },
      },
    },
  );

  private confirmSamePerson(id: number, reason: string | null): void {
    this.confirm.confirmAction(
      () => this.api.decideFreezeListMatch(id, { id, decision: 'Confirmed', reason }),
      {
        header: this.t('compliance.confirm.title'),
        message: this.t('compliance.confirm.message'),
        successMessage: this.t('compliance.decide.saved'),
        severity: 'error',
        acceptLabel: this.t('compliance.decide.submit'),
        acceptIcon: 'pi pi-check',
        acceptSeverity: 'danger',
        onSuccess: () => void this.showDecided(id, false),
      },
    );
  }

  /** The decision has landed; the re-read only shows it. A failure of the re-read is the page's to retry. */
  private async showDecided(id: number, announce = true): Promise<void> {
    try {
      this.matchResource.set(await lastValueFrom(this.api.getFreezeListMatch(id)));
      if (announce) this.toast.success(this.t('compliance.decide.saved'));
    } catch {
      this.matchResource.reload();
    }
  }

  protected retry(): void {
    this.matchResource.reload();
  }
}
