import { Component, computed, inject, input, LOCALE_ID, model, signal } from '@angular/core';
import { outputFromObservable, toObservable } from '@angular/core/rxjs-interop';
import type { ValuableKind } from '@core/api/models';
import { injectT, type TranslateFn } from '@core/i18n';
import { roundAwayFromZero } from '@shared/money';
import { KindButtons, type KindButton } from '@shared/valuables/kind-buttons/kind-buttons';
import {
  GoldCoinCatalog,
  kindIcon,
  kindTone,
  VALUABLE_KINDS,
  ValuableNamer,
  valuablesOf,
  type ValuableEntry,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { ValuableQuickAdd } from '@shared/valuables/valuable-quick-add/valuable-quick-add';
import {
  enterLine,
  linesTally,
  stepLine,
  ValuableLineList,
  type LineStep,
  type ValuableLine,
} from '../valuable-lines/valuable-lines';

/**
 * The kind buttons a drawer screen opens its tiles from: every kind, A–Z by the name on screen,
 * collated so ç, ğ, ı, ö, ş, ü sit beside their bare forms. Given the kinds a drawer holds, the rest
 * are greyed.
 */
export function drawerKindButtons(
  t: TranslateFn,
  locale: string,
  held: ReadonlySet<ValuableKind> | null = null,
): KindButton<ValuableKind>[] {
  const collator = new Intl.Collator(locale);

  return VALUABLE_KINDS.map((kind) => ({
    value: kind,
    label: t(`valuable.kind.${kind}`),
    icon: `${kindIcon(kind)} ${kindTone(kind)}`,
    disabled: held !== null && !held.has(kind),
  })).sort((a, b) => collator.compare(a.label, b.label));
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
  host: { class: 'flex flex-col gap-3' },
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

  protected readonly open = signal<ValuableKind | null>(null);

  /** What the open box last reported — read only while a kind is open. */
  protected readonly boxHolding = signal(false);

  /** A figure typed in the box and not yet added — the dialog does not send while one is. */
  protected readonly holding = computed(() => this.open() !== null && this.boxHolding());

  readonly holdingChange = outputFromObservable(toObservable(this.holding));

  protected readonly added = computed(() => linesTally(this.lines()));

  /** What is still there to take once the list is counted — the tiles' cap. */
  protected readonly remaining = computed<ValuableStock | null>(() => {
    const stock = this.stock();
    const added = this.added();

    return stock === null
      ? null
      : { quantityOf: (ref) => roundAwayFromZero(stock.quantityOf(ref) - added.quantityOf(ref), 2) };
  });

  /** Every kind; one the drawer holds nothing of is greyed while the entry takes out. */
  protected readonly buttons = computed(() =>
    drawerKindButtons(this.t, this.locale, this.heldKinds()),
  );

  /**
   * The kinds the drawer holds any of that a tile can offer, or null when nothing is capped. A retired
   * coin still in the drawer does not count: no tile offers it, so its kind would open onto nothing.
   */
  private readonly heldKinds = computed<ReadonlySet<ValuableKind> | null>(() => {
    const stock = this.stock();
    if (stock === null) return null;

    const coins = this.catalog.selectableCoins();

    return new Set(
      VALUABLE_KINDS.filter((kind) =>
        valuablesOf(kind, coins).some((ref) => stock.quantityOf(ref) > 0),
      ),
    );
  });

  protected pick(kind: ValuableKind): void {
    this.open.update((open) => (open === kind ? null : kind));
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
