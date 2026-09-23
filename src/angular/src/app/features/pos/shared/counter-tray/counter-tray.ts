import { Component, computed, input, linkedSignal, output, signal } from '@angular/core';
import { outputFromObservable, toObservable } from '@angular/core/rxjs-interop';
import type { DisplayCurrency, TenderKind, ValuableKind, ValuationSide } from '@core/api/models';
import { injectT } from '@core/i18n';
import { LoadError } from '@shared/ui';
import { KindButtons, type KindButton } from '@shared/valuables/kind-buttons/kind-buttons';
import type { ValuableEntry, ValuableStock } from '@shared/valuables/valuable';
import { ValuableQuickAdd } from '@shared/valuables/valuable-quick-add/valuable-quick-add';
import { injectPriceBoard } from '../price-board';

/** A palette entry and the board's price for one unit of it — null when nothing quotes it. */
export interface PricedEntry {
  readonly entry: ValuableEntry;
  readonly price: number | null;
}

/**
 * One basket's way in: the kind buttons, and the tray of tiles a button opens under them.
 *
 * <p><b>A button opens a tray, not a dialog.</b> The tray stays open while the seller taps — two
 * çeyrek, a yarım, 5 gr of 22 ayar — and closes when its button is pressed again. Nothing covers the
 * basket, so every tap is seen landing in it. A button with no tray — a card, a wire — is handed back
 * to the caller, which opens the dialog those always need.</p>
 *
 * <p><b>The prices come with the tray.</b> Its side of the board is loaded as the counter opens and
 * kept fresh while a tray is open, so a tap adds its line at once. Each entry leaves with the board's
 * price attached; what to do with one that has none is the basket's decision, not this one's.</p>
 *
 * <p>Generic over the button's kind for {@link KindButtons}' reason: the giving basket is a
 * `ValuableKind` and the taking one a `TenderKind`, and neither can be handed the other's.</p>
 */
@Component({
  selector: 'app-counter-tray',
  imports: [KindButtons, LoadError, ValuableQuickAdd],
  templateUrl: './counter-tray.html',
  host: { class: 'flex flex-col gap-3' },
})
export class CounterTray<T extends ValuableKind | TenderKind> {
  protected readonly t = injectT();

  readonly buttons = input.required<readonly KindButton<T>[]>();

  /** Which way the metal moves: the shop sells what it gives and buys what it takes. */
  readonly side = input.required<ValuationSide>();
  readonly currency = input.required<DisplayCurrency>();

  /** What the drawer can still give — the giving basket only. */
  readonly stock = input<ValuableStock | null>(null);

  /** What the basket already holds of each valuable, drawn as the tiles' badges. */
  readonly added = input.required<ValuableStock>();

  /** What the row a typed amount replaces holds — `SaleDraft.itemEntryLines` / `tenderEntryLines`. */
  readonly replaces = input<ValuableStock | null>(null);

  /** What money at par opens on: the amount still owed on this side of the counter. */
  readonly suggestedAmount = input<number | null>(null);

  /** Keeps the two baskets' amount boxes apart — both trays are on screen from `lg` up. */
  readonly idPrefix = input.required<string>();

  /** The substance a button opens a tray of, or null for a button that opens its own dialog. */
  readonly trayKind = input.required<(kind: T) => ValuableKind | null>();

  /**
   * Whether a substance may join the fiş at all. Asked as its button is pressed, so a silver tray
   * never opens on a gold fiş; the caller says why.
   */
  readonly admits = input<(kind: ValuableKind) => boolean>(() => true);

  readonly entered = output<PricedEntry>();

  /** A button with no tray — the caller opens the dialog it needs. */
  readonly dialogPicked = output<T>();

  /**
   * The open button — closed when that button leaves the grid, as the metals do the moment a watch
   * makes the fiş money-only. A button that merely greys stays open: the seller just emptied that
   * drawer from this tray and is looking at the count they made.
   */
  protected readonly open = linkedSignal<readonly KindButton<T>[], T | null>({
    source: this.buttons,
    computation: (buttons, previous) =>
      previous?.value != null && buttons.some((button) => button.value === previous.value)
        ? previous.value
        : null,
  });

  protected readonly openKind = computed(() => {
    const open = this.open();

    return open === null ? null : this.trayKind()(open);
  });

  /** What the open box last reported — read only while a tray is open. */
  protected readonly boxHolding = signal(false);

  /**
   * Whether this basket's amount box holds a figure not yet added. False the moment the tray closes:
   * the box is gone, and with it the figure.
   */
  readonly holdingChange = outputFromObservable(
    toObservable(computed(() => this.openKind() !== null && this.boxHolding())),
  );

  protected readonly board = injectPriceBoard({
    side: this.side,
    quoteIn: this.currency,
    active: computed(() => this.openKind() !== null),
  });

  protected pick(kind: T): void {
    if (this.open() === kind) {
      this.open.set(null);
      return;
    }

    const substance = this.trayKind()(kind);

    if (substance === null) {
      this.dialogPicked.emit(kind);
      return;
    }

    if (this.admits()(substance)) this.open.set(kind);
  }

  protected enter(entry: ValuableEntry): void {
    this.entered.emit({ entry, price: this.board.priceOf(entry.ref) });
  }
}
