import { Component, input, output } from '@angular/core';
import type { OrderChoiceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/**
 * A note box's ready-made notes, as one-tap buttons under it — the tenant's own list from "Katalog ve ayarlar"
 * ("Görselden sonra havale bekleniyor"). A tap adds the note to what the box holds; the box still takes any text,
 * so a picked note can be finished by hand. Draws nothing while the tenant has none.
 */
@Component({
  selector: 'app-note-choices',
  imports: [ButtonDirective],
  template: `
    @if (choices().length) {
      <div
        class="flex flex-wrap gap-1.5"
        role="group"
        [attr.aria-label]="t('orderTracking.choices.pick')"
      >
        @for (choice of choices(); track choice) {
          <button
            pButton
            type="button"
            size="small"
            severity="secondary"
            [outlined]="true"
            class="max-w-full text-left whitespace-normal"
            (click)="picked.emit(choice)"
          >
            <i class="pi pi-plus" aria-hidden="true"></i>
            <span>{{ choice }}</span>
          </button>
        }
      </div>
    }
  `,
})
export class NoteChoices {
  protected readonly t = injectT();

  readonly choices = input<readonly string[]>([]);

  /** The note tapped — the box adds it with {@link withNote}. */
  readonly picked = output<string>();
}

/** A box's text with a picked note added: on a line of its own after what is there, and never twice. */
export const withNote = (current: string, note: string): string => {
  const text = current.trimEnd();
  if (text.split('\n').some((line) => line.trim() === note)) return current;
  return text ? `${text}\n${note}` : note;
};

/** Turkish alphabetical order — the tenant's lists, sorted as it reads them. */
export const turkishOrder = new Intl.Collator('tr');

/**
 * The words of a list's entries that are in use — what a box offers to pick. An entry turned off is offered only where
 * an order holds it (`listedOptions`), so an edit keeps it.
 */
export const activeNames = (entries: readonly OrderChoiceDto[] | undefined): string[] =>
  (entries ?? []).filter((entry) => entry.isActive).map((entry) => entry.name);

/**
 * A filter's choices over a list an order is picked from (cancel reasons, payment notes): the entries in use — and
 * `inUseExtra`, the system's own — then the ones turned off under a heading of their own. Orders still hold those, and a
 * filter that could not name them would leave them unfindable. The value the address holds is kept though the list lacks
 * it. `grouped` says whether the box draws the headings: only when there is an old entry to put under one.
 */
export const groupedChoices = (
  entries: readonly OrderChoiceDto[] | undefined,
  inUseExtra: readonly string[],
  held: string | null,
  labels: { open: string; retired: string },
): { grouped: boolean; options: unknown[] } => {
  const retired = (entries ?? [])
    .filter((entry) => !entry.isActive)
    .map((entry) => entry.name)
    .sort(turkishOrder.compare);
  const active = [...activeNames(entries), ...inUseExtra];
  const unknown = held !== null && !active.includes(held) && !retired.includes(held);
  const open = listedOptions(active, unknown ? held : null);
  if (retired.length === 0) return { grouped: false, options: open };
  return {
    grouped: true,
    options: [
      { label: labels.open, items: open },
      { label: labels.retired, items: retired.map((name) => ({ name })) },
    ],
  };
};

/**
 * A pick-only box's choices — the payment note, a plating the web shop does not sell: the tenant's list in Turkish
 * alphabetical order, never typed. The value an order already holds is offered too, though the list has since dropped
 * it, so an edit keeps it.
 */
export const listedOptions = (
  choices: readonly string[],
  held: string | null,
): { name: string }[] =>
  [...new Set(held ? [...choices, held] : choices)]
    .sort(turkishOrder.compare)
    .map((name) => ({ name }));

// Alike as the server matches a filter value (`OrderText.Choice`, then the database's Turkish collation): every run of
// white space one space, and case set aside the Turkish way — "ince" is "İNCE", "ınce" is not — a mark still a letter.
const spaced = (value: string) => value.trim().replace(/\s+/g, ' ');
const sameChoice = new Intl.Collator('tr', { sensitivity: 'accent' });

/**
 * A piece filter's choices: the web shop's values in the order they come, and the one the filter holds kept at the end
 * though the list lacks it — the filter picked for another product. A value typed by hand into the address ("60  cm",
 * "kalp") is the list's entry it matches, as the server reads it in any spacing or case: that entry reads as the list
 * spells it and stands for the value as typed, so the box shows it picked and the filter — the list's question, the
 * address — is left as it is.
 */
export const filterOptions = (
  values: readonly string[],
  held: string | null,
): { label: string; value: string }[] => {
  const typed =
    held === null || values.includes(held)
      ? undefined
      : values.find((value) => sameChoice.compare(spaced(value), spaced(held)) === 0);
  return [
    ...values.map((value) => ({ label: value, value: value === typed ? held! : value })),
    ...(held !== null && !values.includes(held) && typed === undefined
      ? [{ label: held, value: held }]
      : []),
  ];
};

/**
 * A box's choices in the order they come — the web shop's values, sizes by their number — and the one held kept at the
 * end though the list lacks it: the filter picked for another product, the value the web shop has since dropped from a
 * piece's option. The box still shows what it holds.
 */
export const keptOptions = (values: readonly string[], held: string | null): { name: string }[] =>
  [...values, ...(held && !values.includes(held) ? [held] : [])].map((name) => ({ name }));
