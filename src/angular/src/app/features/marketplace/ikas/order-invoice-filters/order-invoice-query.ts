import { computed, linkedSignal, signal, type Signal } from '@angular/core';
import { form, maxLength, type FieldTree } from '@angular/forms/signals';
import type { TranslateFn } from '@core/i18n';
import { sameRequest } from '@core/ui';
import { datePresetLabel, presetWindow, type ListPreset } from '@shared/utils/date-presets';
import { isCompleteRange, type DateRange } from '@shared/utils/date-range';
import { format } from 'date-fns';

/**
 * The window a list shows: a preset — "Tümü" among them — or a range picked by hand, `[from, to]`. Typed as
 * the range picker types it; mid-pick it holds `[from, null]`, which is not yet a question.
 */
export interface ListPeriod {
  preset: ListPreset;
  range: DateRange;
}

/** What the table debounces: everything but the period, which is the list's tab. */
export interface KindAndNumber<K extends string> {
  /** The one thing the list is narrowed by — the status of a refusal, the kind of a closure. */
  kind: K | null;
  /** The start of an order's number. */
  search: string;
}

/** What the form holds: the period, and the filters inside the panel. */
export interface OrderInvoiceDraft<K extends string> extends KindAndNumber<K> {
  period: ListPeriod;
}

/** The narrowing both lists of orders' invoices share, as the tab that owns it reads it. */
export interface OrderInvoiceQuery<K extends string> {
  readonly form: FieldTree<OrderInvoiceDraft<K>>;
  /** The criteria `TableState` debounces. Equal by value, so moving the period never restarts the debounce. */
  readonly filters: Signal<KindAndNumber<K>>;
  /** The period the list asks for — the last whole one while a hand-picked range has only its first end. */
  readonly period: Signal<ListPeriod>;
  /** "Clear": the kind and the number go, the tab stays where it is. */
  clear(): void;
}

/**
 * The server's limit on the number box (`OrderInvoiceListFilters.SearchMaxLength`, the width of the column it
 * is matched against), held here so the box stops at it instead of a 400.
 */
const SEARCH_MAX_LENGTH = 64;

/** A hand-picked window needs both ends before it is a question. */
const isWhole = ({ preset, range }: ListPeriod): boolean =>
  preset !== 'custom' || isCompleteRange(range);

/**
 * How "Kesilemeyenler" and "İptal / İade" are narrowed: one kind, a period, an order number — the same three
 * questions over two lists, as the server's `OrderInvoiceListFilters` asks them.
 *
 * <p><b>Every day, to begin with.</b> These lists are what is left to do, and the tab above them counts all
 * of it; a list that opened on the last three days, as the orders do, would show fewer rows than its own tab
 * promises and hide the oldest — the ones most overdue.</p>
 *
 * <p>Called from a field initializer: the form needs the component's injection context.</p>
 */
export function orderInvoiceQuery<K extends string>(): OrderInvoiceQuery<K> {
  const noFilters = (): KindAndNumber<K> => ({ kind: null, search: '' });
  const draft = signal<OrderInvoiceDraft<K>>({
    period: { preset: 'all', range: null },
    ...noFilters(),
  });

  return {
    form: form(draft, (path) => maxLength(path.search, SEARCH_MAX_LENGTH)),
    filters: computed(() => ({ kind: draft().kind, search: draft().search }), {
      equal: sameRequest,
    }),
    // Choosing "Aralık" with no dates yet, or with the first only, leaves the last whole period standing: the
    // list keeps its answer while the second date is picked, rather than emptying and making the reader wait twice.
    period: linkedSignal<ListPeriod, ListPeriod>({
      source: () => draft().period,
      computation: (period, previous) => (isWhole(period) || !previous ? period : previous.value),
    }),
    clear: () => draft.update((current) => ({ ...current, ...noFilters() })),
  };
}

/** The days a period asks for, as both endpoints take them — nothing at all for "Tümü". */
export function periodWindow({ preset, range }: ListPeriod): { From?: string; To?: string } {
  return presetWindow(preset, range?.[0], range?.[1]);
}

/** What both endpoints are asked besides the list's own kind: the period's days and the number's start. */
export function orderInvoiceParams(
  period: ListPeriod,
  search: string | undefined,
): { From?: string; To?: string; SearchTerm?: string } {
  return { ...periodWindow(period), SearchTerm: search?.trim() || undefined };
}

/**
 * The period in words — beside the record count on a phone, where the picker lives inside the folded panel.
 * Read off the applied period, so a half-picked range never names days not asked for.
 */
export function periodSummary({ preset, range }: ListPeriod, t: TranslateFn): string {
  return preset === 'custom' && isCompleteRange(range)
    ? `${format(range[0], 'dd.MM.yyyy')} – ${format(range[1], 'dd.MM.yyyy')}`
    : datePresetLabel(preset, t);
}
