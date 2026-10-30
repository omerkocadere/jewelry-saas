import { formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, output } from '@angular/core';
import type { InvoicePulseDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { invoicingModeTag } from '@shared/invoicing/invoice-labels';
import { formatMoney } from '@shared/money';
import { LoadError } from '@shared/ui';
import { Card } from 'primeng/card';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { PulsePeriod } from '../sales-calendar';

/**
 * What the tenant invoiced in the selected period: how many, and what they came to.
 *
 * **Two figures and nothing else.** "Bugün kaç fatura kesildi, kaç liralık" is a question with a
 * two-number answer, and the fiş list is where a single invoice is opened.
 *
 * **Nought is printed, not hidden.** A day with no invoice reads "0 adet · 0,00 ₺" — the answer —
 * rather than a card that is missing on some days and there on others.
 *
 * **A demo's invoices say that they are a demo's.** The count includes whatever the tenant's mode
 * issues, and three demo invoices are not three invoices at the tax office; the tag is what stops the
 * figure being read as one.
 *
 * Presentational, like the list beside it: the request is the report's.
 */
@Component({
  selector: 'app-period-invoices',
  host: { class: 'block' },
  imports: [Card, LoadError, Skeleton, Tag],
  // The heading is above the card, as on the panels it sits in a row with: three cards whose titles
  // are in different places do not share a top edge. `min-h-9` is the toggle that one of them carries.
  template: `
    <section class="flex flex-col gap-4">
      <h2 class="text-color m-0 flex min-h-9 items-center text-lg font-semibold">{{ title() }}</h2>

      <p-card>
        @if (failed()) {
          <app-load-error
            [message]="t('reports.period.invoices.loadError')"
            (retry)="retry.emit()"
          />
        } @else if (totals(); as issued) {
          <p class="m-0 flex flex-wrap items-baseline gap-x-2 gap-y-1">
            <!-- The count and the total are one reading and one size: a figure set huge beside a
                 muted one tells the reader the money matters less than the number of slips. -->
            <span class="text-lg font-semibold tabular-nums text-color whitespace-nowrap">
              {{ issued.count }} {{ t('common.pieceUnit') }}
            </span>
            <span class="text-lg font-semibold tabular-nums text-color whitespace-nowrap">
              · {{ issued.total }}
            </span>
            @if (modeTag(); as mode) {
              <p-tag [severity]="mode.severity" [value]="mode.label" />
            }
          </p>
          <p class="m-0 mt-1 text-sm text-muted-color">{{ t('reports.period.invoices.basis') }}</p>
        } @else {
          <p-skeleton height="2.5rem" />
        }
      </p-card>
    </section>
  `,
})
export class PeriodInvoices {
  /** Null until the first answer. */
  readonly pulse = input.required<InvoicePulseDto | null>();

  readonly failed = input.required<boolean>();

  readonly period = input.required<PulsePeriod>();

  /** What the period is called on this page — "Bugün", or the day's own date. */
  readonly periodLabel = input.required<string>();

  readonly retry = output<void>();

  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  protected readonly title = computed(() =>
    this.t('reports.pulse.scopedTitle', {
      title: this.t('reports.period.invoices.title'),
      period: this.periodLabel(),
    }),
  );

  protected readonly totals = computed(() => {
    const issued = this.pulse()?.[this.period()];

    return issued
      ? {
          count: formatNumber(issued.issuedCount, this.locale, '1.0-0'),
          // Lira, whatever currency the tenant prices in: nothing else is invoiced.
          total: formatMoney(issued.issuedTotal, this.locale, 'TRY'),
        }
      : null;
  });

  /**
   * Named only outside live invoicing, where the figure would otherwise be read as real invoices —
   * in the words and the colour every invoice screen marks a demo or a test with
   * ({@link invoicingModeTag}), so the same tenant is not "Demo" in amber on a fiş and in grey here.
   */
  protected readonly modeTag = computed(() => invoicingModeTag(this.pulse()?.mode, this.t));
}
