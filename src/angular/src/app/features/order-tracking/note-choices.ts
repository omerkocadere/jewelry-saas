import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/**
 * A note box's ready-made notes, as one-tap buttons under it — the shop's own list from "Katalog ve ayarlar"
 * ("Görselden sonra havale bekleniyor"). A tap adds the note to what the box holds; the box still takes any text,
 * so a picked note can be finished by hand. Draws nothing while the shop has none.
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

/** Turkish alphabetical order — the shop's lists, sorted as it reads them. */
export const turkishOrder = new Intl.Collator('tr');

/**
 * A pick-only box's choices — the payment note, a plating the web shop does not sell: the shop's list in Turkish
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
 * The list's own spelling of a value typed by hand — an address's "60  cm" or "kalp" — so the box holds the one entry it
 * lists: the server reads the value in any spacing or case, so the filter is the same. The value as typed when the list
 * has no such entry, or holds it already.
 */
export const listedSpelling = (values: readonly string[], typed: string | null): string | null =>
  typed === null || values.includes(typed)
    ? typed
    : (values.find((value) => sameChoice.compare(spaced(value), spaced(typed)) === 0) ?? typed);

/**
 * A box's choices in the order they come — the web shop's values, sizes by their number — and the one held kept at the
 * end though the list lacks it: the filter picked for another product, the value the web shop has since dropped from a
 * piece's option. The box still shows what it holds.
 */
export const keptOptions = (values: readonly string[], held: string | null): { name: string }[] =>
  [...values, ...(held && !values.includes(held) ? [held] : [])].map((name) => ({ name }));
