import {
  afterRenderEffect,
  Component,
  DOCUMENT,
  ElementRef,
  inject,
  input,
  output,
} from '@angular/core';
import { ButtonDirective } from 'primeng/button';
import { kindIcon, kindOfShelf, kindTone, type ValuableShelf } from '../valuable';

/** One button in the grid: what it picks, what it says, the icon over the label, and whether it may
 *  be pressed at all. */
export interface KindButton<T extends string> {
  readonly value: T;
  readonly label: string;
  readonly icon: string;
  /** Greyed and unpressable — the sell grid marks a substance the drawer holds none of. */
  readonly disabled?: boolean;
}

/**
 * A kind of valuable as a button: the label the caller chose, over the kind's own glyph in its metal's
 * tone — {@link kindIcon} and {@link kindTone}, which are meant to be worn together. The label is the
 * caller's because the counter says "Hurda" on a 105 px button where a drawer row says "Hurda Altın".
 *
 * <p>Generic over what the button picks, so each grid keeps its own answer: the counter's buttons are
 * kinds and emit a `ValuableKind`; a drawer dialog's are shelves — gold is two of them — and emit a
 * {@link ValuableShelf}. Either way the glyph is the one of the kind the shelf is made of.</p>
 */
export function valuableKindButton<S extends ValuableShelf>(
  shelf: S,
  label: string,
): KindButton<S> {
  const kind = kindOfShelf(shelf);

  return { value: shelf, label, icon: `${kindIcon(kind)} ${kindTone(kind)}` };
}

/**
 * The buttons A–Z by the label on screen, in the reader's own language.
 *
 * <p>Collated rather than compared with `<`: Turkish orders ç, ğ, ı, ö, ş, ü after their bare forms
 * rather than after z, so codepoint order would put "Çeyrek" past every unaccented word. And sorted
 * here rather than listed in order, because "alphabetical" is a different order in each of the three
 * languages — "Nakit" sits sixth in Turkish and "Cash" first in English.</p>
 *
 * <p>A copy, never the caller's array sorted in place.</p>
 */
export function sortedByLabel<T extends string>(
  buttons: readonly KindButton<T>[],
  locale: string,
): KindButton<T>[] {
  const collator = collatorFor(locale);

  return [...buttons].sort((a, b) => collator.compare(a.label, b.label));
}

/**
 * One collator per locale, kept: every grid re-sorts whenever a basket changes what it greys, and a
 * collator is costly to build and free to reuse. The locale is fixed for the tab (`setLanguage()`
 * reloads), so this holds one entry in practice.
 */
const COLLATORS = new Map<string, Intl.Collator>();

function collatorFor(locale: string): Intl.Collator {
  let collator = COLLATORS.get(locale);

  if (!collator) {
    collator = new Intl.Collator(locale);
    COLLATORS.set(locale, collator);
  }

  return collator;
}

/**
 * The grid of kind buttons a valuable is picked from — both POS baskets and the drawer dialogs.
 *
 * <p>One component because every screen that moves a valuable asks the same first question about the
 * same substances. What differs between them is the list, not the interaction.</p>
 *
 * <p><b>Three across at 375 px, not four.</b> Four fits the touch target and then truncates
 * "Sarrafiye" and "Gram Altın" to "Sarra…", and a button nobody can read is a button pressed
 * wrongly. The rule lives here so one screen cannot drift from another.</p>
 *
 * <p><b>With a kind open, the grid folds into one scrolling row.</b> The tray of that kind's tiles
 * opens under this component, and three rows of 88 px tiles above it put the tray below the fold of
 * a 667 px phone — the seller would scroll before every tap. The row keeps every kind one tap away,
 * so switching from Sarrafiye to Gram Altın is still a single press, and pressing the open kind again
 * is how the caller closes the tray.</p>
 *
 * <p>Generic over the kind so each caller keeps its own enum: the items grid emits a `ValuableKind`
 * and the tenders grid a `TenderKind`, and neither can be handed the other's.</p>
 */
@Component({
  selector: 'app-kind-buttons',
  imports: [ButtonDirective],
  templateUrl: './kind-buttons.html',
  host: {
    // A container, so the columns follow the tray's width rather than the window's.
    class: '@container block',
    '(focusin)': 'focusIn($event)',
    '(focusout)': 'focusOut($event)',
  },
})
export class KindButtons<T extends string> {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly document = inject(DOCUMENT);

  readonly options = input.required<readonly KindButton<T>[]>();

  /** The kind whose tray is open, or null while none is. */
  readonly active = input<T | null>(null);

  readonly picked = output<T>();

  /**
   * The kind of the button that holds focus in here, kept through the moment it leaves the page.
   *
   * <p>Opening or closing a tray swaps the grid for the strip, and the pressed button goes with the
   * form it was in — the browser drops focus to `&lt;body&gt;` without a `focusout` that says where to.
   * Only a move to somewhere else on the page forgets it.</p>
   */
  private focusedKind: string | null = null;

  constructor() {
    // It moves focus and the strip's scroll, as the form swaps — which is when the open kind changes.
    // Measured first and moved after, so the browser lays the page out once rather than again between
    // the reading and the moving.
    afterRenderEffect({
      earlyRead: () => {
        const active = this.active();
        return { refocus: this.lostFocus(), reveal: active === null ? null : this.offCentre() };
      },
      write: (plan) => {
        const { refocus, reveal } = plan();
        refocus?.focus({ preventScroll: true });
        reveal?.strip.scrollBy({ left: reveal.left });
      },
    });
  }

  protected focusIn(event: FocusEvent): void {
    this.focusedKind = (event.target as HTMLElement).dataset['kind'] ?? null;
  }

  protected focusOut(event: FocusEvent): void {
    const to = event.relatedTarget as Node | null;

    if (to !== null && !this.host.nativeElement.contains(to)) this.focusedKind = null;
  }

  /** The pressed kind's button in whichever form now draws it, when focus was lost — else null. */
  private lostFocus(): HTMLElement | null {
    const current = this.document.activeElement;

    if (this.focusedKind === null || (current !== null && current !== this.document.body))
      return null;

    return this.host.nativeElement.querySelector<HTMLElement>(
      `button[data-kind="${this.focusedKind}"]`,
    );
  }

  /**
   * How far the strip scrolls to bring the open chip into its middle, when it is not already in
   * view. A phone's strip is wider than the screen, and a tray opened from the grid on Sarrafiye or
   * Havale left its own chip past the edge — nothing on screen said which kind the tiles were. Along
   * the strip only: the page does not move. A strip that wraps has nothing to scroll, and this does
   * nothing there.
   */
  private offCentre(): { strip: Element; left: number } | null {
    const strip = this.host.nativeElement.querySelector('[data-strip]');
    const chip = strip?.querySelector('[aria-pressed="true"]');

    if (!strip || !chip) return null;

    const along = strip.getBoundingClientRect();
    const open = chip.getBoundingClientRect();

    if (open.left >= along.left && open.right <= along.right) return null;

    return { strip, left: open.left - along.left - (along.width - open.width) / 2 };
  }
}
