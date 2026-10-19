import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import type { FieldTree } from '@angular/forms/signals';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { SIGNAL_FORM } from '@shared/forms';
import { FilterPanel } from '@shared/ui';
import { datePresetOptions, rangeOf, type DatePreset } from '@shared/utils/date-presets';
import { subMonths } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import {
  periodSummary,
  type OrderInvoiceDraft,
  type OrderInvoiceQuery,
} from './order-invoice-query';

/** The ranges the range picker's bar sets in one tap — last year without paging back twelve months. */
type RangeShortcut = Extract<DatePreset, 'today' | 'month' | 'lastMonth' | 'year' | 'lastYear'>;

/**
 * The filter panel of "Kesilemeyenler" and "İptal / İade", laid out as the orders tab lays out its own: the
 * order number in the bar, always in reach; the period beside it from 768 px, inside the panel on a phone with
 * its name kept beside the record count; the list's one kind inside the panel.
 *
 * <p>The two lists differ only in that kind — a refusal's status, a closure's — so it is handed in with its
 * options and its name. Each tab keeps its own `TableState`, which the panel inside reads from the tab.</p>
 */
@Component({
  selector: 'app-order-invoice-filter-panel',
  imports: [
    ButtonDirective,
    DatePicker,
    FilterPanel,
    FloatLabel,
    IconField,
    InputIcon,
    InputText,
    NgTemplateOutlet,
    Select,
    SelectButton,
    SIGNAL_FORM,
  ],
  templateUrl: './order-invoice-filter-panel.html',
})
export class OrderInvoiceFilterPanel<K extends string> {
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  readonly query = input.required<OrderInvoiceQuery<K>>();
  readonly kindOptions = input.required<{ value: K; label: string }[]>();
  /** The kind's name: the select's placeholder, and its accessible name. */
  readonly kindLabel = input.required<string>();

  /**
   * The form, its kind widened to a string. TypeScript cannot map a field tree over a type parameter it has
   * not resolved yet — `form.kind` does not exist on `FieldTree<OrderInvoiceDraft<K>>` inside this class — and
   * the template only binds the field, so nothing here needs to know which kinds it holds.
   */
  protected readonly form = computed(
    () => this.query().form as unknown as FieldTree<OrderInvoiceDraft<string>>,
  );

  /** The orders tab's periods, after "Tümü" — the list opens on all of it. */
  protected readonly presetOptions = computed(() =>
    datePresetOptions(['all', 'today', 'last3Days', 'week', 'month', 'custom'] as const, this.t),
  );

  protected readonly isCustom = computed(() => this.form().period.preset().value() === 'custom');

  /** Only on a phone, where the period sits inside the folded panel. */
  protected readonly summary = computed(() =>
    this.nav.isMobile() ? periodSummary(this.query().period(), this.t) : undefined,
  );

  protected readonly rangeShortcuts = computed(() =>
    datePresetOptions<RangeShortcut>(['today', 'month', 'lastMonth', 'year', 'lastYear'], this.t),
  );

  /**
   * The month the empty picker opens on. Two months side by side end on this one rather than start on it —
   * what these lists hold is in the past, and a calendar opening on next month shows nothing to pick.
   */
  protected readonly pickerOpensOn = computed(() =>
    this.nav.isMobile() ? new Date() : subMonths(new Date(), 1),
  );

  /** A whole range from the picker's bar, in one tap. It is a hand-picked range like any other. */
  protected pickRange(shortcut: RangeShortcut, picker?: DatePicker): void {
    const { from, to } = rangeOf(shortcut, new Date());
    this.form()
      .period()
      .value.set({ preset: 'custom', range: [from, to] });
    picker?.hideOverlay();
  }
}
