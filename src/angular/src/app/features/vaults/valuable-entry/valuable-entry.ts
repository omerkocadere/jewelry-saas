import { Component, computed, inject, input, LOCALE_ID, model, signal } from '@angular/core';
import { outputFromObservable, toObservable } from '@angular/core/rxjs-interop';
import { injectT, type TranslateFn } from '@core/i18n';
import {
  KindButtons,
  sortedByLabel,
  valuableShelfButton,
  type KindButton,
} from '@shared/valuables/kind-buttons/kind-buttons';
import {
  DRAWER_SHELVES,
  GoldCoinCatalog,
  shelfOf,
  shelvesWithStock,
  stockLess,
  tallyOf,
  ValuableNamer,
  valuablesOf,
  type ValuableEntry,
  type ValuableRef,
  type ValuableShelf,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { ValuableQuickAdd } from '@shared/valuables/valuable-quick-add/valuable-quick-add';
import {
  enterLine,
  stepLine,
  ValuableLineList,
  type LineStep,
  type ValuableLine,
} from '../valuable-lines/valuable-lines';

/** What a shelf's button says — gold's two halves by the words a jeweler uses, the rest by their kind. */
function shelfLabel(t: TranslateFn, shelf: ValuableShelf): string {
  switch (shelf) {
    case 'GramGold':
      return t('valuable.gramGold');
    case 'Scrap':
      return t('valuable.scrap');
    default:
      return t(`valuable.kind.${shelf}`);
  }
}

/**
 * The shelf buttons a drawer screen opens its tiles from: gram altın and hurda in place of gold, then
 * the other kinds, A–Z by the name on screen. Given the shelves a drawer holds something on, the rest
 * are greyed.
 */
export function drawerShelfButtons(
  t: TranslateFn,
  locale: string,
  held: ReadonlySet<ValuableShelf> | null = null,
): KindButton<ValuableShelf>[] {
  return sortedByLabel(
    DRAWER_SHELVES.map((shelf) => ({
      ...valuableShelfButton(shelf, shelfLabel(t, shelf)),
      disabled: held !== null && !held.has(shelf),
    })),
    locale,
  );
}

/**
 * How a drawer entry is filled — "3 çeyrek, 10 yarım, 5 gr 22 ayar" — in the drawer dialogs.
 *
 * <p><b>The counter's own way, not a form's.</b> The same kind buttons the POS baskets open from, the
 * same tray of tiles, the same tap-to-count and type-a-weight: a jeweler who has rung up a sale already
 * knows how to record an opening balance. It replaces a searchable select, a quantity box and an
 * "ekle" button, which asked the question three controls at a time.</p>
 *
 * <p><b>What can leave is capped the counter's way too.</b> Given the drawer's holdings, a kind it
 * holds none of is greyed, and a tile stops once the list has taken everything the drawer has. Absent
 * — a deposit, a transfer whose source is not in hand — nothing is capped, and the server stays the
 * authority either way.</p>
 */
@Component({
  selector: 'app-valuable-entry',
  imports: [KindButtons, ValuableLineList, ValuableQuickAdd],
  templateUrl: './valuable-entry.html',
  // A container, so the two columns follow the dialog's width rather than the window's.
  host: { class: '@container block' },
})
export class ValuableEntryPanel {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** The entry's lines — the whole of what the dialog sends. */
  readonly lines = model.required<readonly ValuableLine[]>();

  /** What the drawer holds, when the entry takes something out of it; null when nothing is capped. */
  readonly stock = input<ValuableStock | null>(null);

  readonly idPrefix = input.required<string>();

  protected readonly open = signal<ValuableShelf | null>(null);

  /**
   * The line whose box the tray should open on. Cleared with the kind buttons: a tray built afresh
   * would otherwise open on a line nobody asked for.
   */
  protected readonly target = signal<ValuableRef | null>(null);

  /**
   * Counts the asks to correct a line. The tray is built again for each one — see the template — so
   * its box reads the line as it is on the list, whatever was half-typed in the last box. Setting the
   * box's value from outside did not hold while it had focus.
   */
  protected readonly generation = signal(0);

  /** What the open box last reported — read only while a kind is open. */
  protected readonly boxHolding = signal(false);

  /** A figure typed in the box and not yet added — the dialog does not send while one is. */
  protected readonly holding = computed(() => this.open() !== null && this.boxHolding());

  readonly holdingChange = outputFromObservable(toObservable(this.holding));

  protected readonly added = computed(() => tallyOf(this.lines(), (line) => line.ref));

  /** What is still there to take once the list is counted — the tiles' cap. */
  protected readonly remaining = computed<ValuableStock | null>(() => {
    const stock = this.stock();

    return stock === null ? null : stockLess(stock, this.added());
  });

  /** Every shelf; one the drawer holds nothing of is greyed while the entry takes out. */
  protected readonly buttons = computed(() =>
    drawerShelfButtons(this.t, this.locale, this.heldShelves()),
  );

  /**
   * The shelves the drawer holds any of that a tile can offer, or null when nothing is capped. A retired
   * coin still in the drawer does not count: no tile offers it, so its shelf would open onto nothing.
   */
  private readonly heldShelves = computed<ReadonlySet<ValuableShelf> | null>(() => {
    const stock = this.stock();
    if (stock === null) return null;

    const coins = this.catalog.selectableCoins();

    return shelvesWithStock(
      stock,
      DRAWER_SHELVES.flatMap((shelf) => valuablesOf(shelf, coins)),
    );
  });

  protected pick(shelf: ValuableShelf): void {
    this.target.set(null);
    this.open.update((open) => (open === shelf ? null : shelf));
  }

  /** A weighed or money line corrected: its shelf's tray opens with the box on that line. */
  protected edit(index: number): void {
    const { ref } = this.lines()[index];

    this.open.set(shelfOf(ref));
    this.target.set(ref);
    this.generation.update((n) => n + 1);
  }

  protected enter(entry: ValuableEntry): void {
    this.lines.update((lines) => enterLine(lines, entry, this.namer));
  }

  protected step({ index, delta }: LineStep): void {
    this.lines.update((lines) => stepLine(lines, index, delta, this.namer));
  }

  protected remove(index: number): void {
    this.lines.update((lines) => lines.filter((_, i) => i !== index));
  }
}
