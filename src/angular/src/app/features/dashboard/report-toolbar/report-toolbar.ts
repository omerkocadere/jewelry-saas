import { Component, computed, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';
import { Select } from 'primeng/select';
import { Tooltip } from 'primeng/tooltip';
import { ReportScope } from '../report-scope';

/**
 * The two controls every report screen carries in its header: which store, and read it again.
 *
 * One component rather than the same markup in three headers, because the store picker is one
 * setting ({@link ReportScope}) and three copies of it are three chances to bind it differently.
 * The refresh is the host screen's to perform — only it knows which requests it made.
 */
@Component({
  selector: 'app-report-toolbar',
  host: { class: 'flex items-center gap-2 min-w-0' },
  imports: [ButtonDirective, FormsModule, Select, Tooltip],
  template: `
    <!-- No showClear. The list's own first entry is "Tüm Mağazalar", so an X would be a second way
         to say the same thing — and the two disagreed once: the option carries undefined, the X wrote
         null. ReportScope.storeId reads either as "every store", however it arrives. -->
    @if (storeOptions().length > 2) {
      <p-select
        class="min-w-0 flex-1 sm:flex-none sm:min-w-52"
        [options]="storeOptions()"
        [(ngModel)]="scope.selected"
        optionLabel="label"
        optionValue="value"
        [ariaLabel]="t('reports.storeFilter')"
        [placeholder]="t('reports.storeFilter')"
      />
    }

    <!-- Disabled while a request is in flight, so a second tap cannot stack another set on top. -->
    <button
      pButton
      iconOnly
      type="button"
      severity="secondary"
      [text]="true"
      [attr.aria-label]="t('common.refresh')"
      [pTooltip]="t('common.refresh')"
      tooltipPosition="bottom"
      [disabled]="refreshing()"
      (click)="refresh.emit()"
    >
      <i class="pi pi-refresh" [class.pi-spin]="refreshing()"></i>
    </button>
  `,
})
export class ReportToolbar {
  private readonly lookup = inject(LookupData);
  protected readonly scope = inject(ReportScope);
  protected readonly t = injectT();

  /** Whether any of the host's requests is still out — the button spins and waits on it. */
  readonly refreshing = input.required<boolean>();

  readonly refresh = output<void>();

  /**
   * "Every store", then each one. A tenant with a single store gets no picker at all: one store and
   * "every store" are the same report, and a control that changes nothing is noise in a phone header.
   */
  protected readonly storeOptions = computed<{ label: string; value: number | undefined }[]>(() => [
    { label: this.t('reports.allStores'), value: undefined },
    ...this.lookup.stores().map((store) => ({ label: store.name, value: store.id })),
  ]);
}
