import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type { SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { balanceToneClass, SettlementPipe, settlementUnitOptions } from '@shared/money';
import { EmptyState, ExportButton, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { format } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';

/**
 * The cari ekstre — the page a customer is handed when they ask "bende ne kadar kaldı".
 *
 * <p><b>One register per page.</b> The unit is a required choice, not a filter that can be cleared:
 * a statement mixing lira and grams is a column of numbers in no unit at all, and the customer
 * reading it has no way to tell which. This is the same rule the query enforces server-side.</p>
 *
 * <p>Opens on the current month. A jeweler reaching for an ekstre is almost always settling the
 * month, and an empty date pair would make them fill two pickers on a phone before seeing anything.</p>
 */
@Component({
  selector: 'app-customer-statement',
  imports: [
    GuideDrawer,
    ButtonDirective,
    DatePicker,
    DatePipe,
    EmptyState,
    ExportButton,
    FloatLabel,
    LoadError,
    PageHeader,
    RouterLink,
    Select,
    SettlementPipe,
    SIGNAL_FORM,
    Skeleton,
  ],
  templateUrl: './customer-statement.html',
})
export class CustomerStatement {
  private readonly api = inject(CurrentAccountsService);
  protected readonly t = injectT();

  /**
   * Bound from `/customers/:id/statement` by `withComponentInputBinding()`. `numberAttribute`
   * because a route param arrives as a string.
   */
  readonly id = input.required({ transform: numberAttribute });

  protected readonly customerId = this.id;

  private static thisMonth() {
    const now = new Date();

    return {
      unit: 'TRY' as SettlementUnit,
      from: new Date(now.getFullYear(), now.getMonth(), 1),
      to: now,
    };
  }

  private readonly criteria = signal(CustomerStatement.thisMonth());

  /** No validators: the model *is* the criteria, and every field has a value from the start. */
  protected readonly filterForm = form(this.criteria);

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({ id: this.customerId(), ...this.criteria() }),
    stream: ({ params }) =>
      this.api.getStatement(
        params.id,
        {
          Unit: params.unit,
          From: params.from.toISOString(),
          To: params.to.toISOString(),
        },
        suppressErrors(),
      ),
  });

  protected readonly statement = valueOr(this.resource, null);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly unit = computed(() => this.criteria().unit);
  protected readonly balanceTone = balanceToneClass;

  /**
   * Positive is what the customer owes. Spelled out beside the closing figure rather than left to
   * colour — this is the one number on the page the customer will act on.
   */
  protected readonly closingLabel = computed(() => {
    const closing = this.statement()?.closingBalance ?? 0;
    if (closing > 0) return this.t('currentAccount.customerOwes');
    if (closing < 0) return this.t('currentAccount.shopOwes');

    return this.t('currentAccount.settled');
  });

  /** The same rows the screen shows, as a spreadsheet — the server rebuilds them from one loader. */
  protected readonly exportFn = () => {
    const { unit, from, to } = this.criteria();

    return this.api.exportStatement(this.customerId(), {
      Unit: unit,
      From: from.toISOString(),
      To: to.toISOString(),
    });
  };

  /** A factory, not a computed: the range must be the one in the pickers at click time. */
  protected readonly exportFileName = (): string => {
    const { from, to } = this.criteria();

    return `${this.t('export.filePrefix.statement')}-${format(from, 'yyyy-MM-dd')}_${format(to, 'yyyy-MM-dd')}.xlsx`;
  };
}
