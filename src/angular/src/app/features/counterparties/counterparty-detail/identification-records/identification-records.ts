import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { IdentificationService } from '@core/api/identification/identification.service';
import type { VerificationListItemDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, LoadError } from '@shared/ui';
import { Skeleton } from 'primeng/skeleton';
import { IdentificationRecordDialog } from './identification-record-dialog';
import { purposeOf } from './identification-purpose';

/**
 * A customer's identification records (kimlik tespiti), newest first — the owner's way to show an auditor what was
 * kept (md. 46: "istenince ibraz"). A line says when, how, by whom and what for; pressing it opens the record.
 *
 * A customer has a handful of records over the years, so this is a list in one box rather than a paged table.
 */
@Component({
  selector: 'app-identification-records',
  imports: [DatePipe, EmptyState, IdentificationRecordDialog, LoadError, Skeleton],
  templateUrl: './identification-records.html',
})
export class IdentificationRecords {
  private readonly api = inject(IdentificationService);
  protected readonly t = injectT();

  readonly counterpartyId = input.required<number>();

  // Toast suppressed: the list says its own failure, with its retry.
  private readonly resource = rxResource({
    params: () => this.counterpartyId(),
    stream: ({ params }) => this.api.getCounterpartyVerifications(params, suppressErrors()),
  });

  protected readonly records = valueOr(this.resource, undefined);
  protected readonly failed = computed(
    () => this.resource.status() === 'error' && this.records() === undefined,
  );

  protected readonly openId = signal<number | null>(null);
  protected readonly dialogVisible = signal(false);

  protected reload(): void {
    this.resource.reload();
  }

  protected open(id: number): void {
    this.openId.set(id);
    this.dialogVisible.set(true);
  }

  protected purpose(record: VerificationListItemDto): string {
    return purposeOf(this.t, record);
  }
}
