import { Component, computed, input, linkedSignal, output, signal } from '@angular/core';
import { outputFromObservable, toObservable } from '@angular/core/rxjs-interop';
import type { DisplayCurrency, TenderKind, ValuableKind, ValuationSide } from '@core/api/models';
import { injectT } from '@core/i18n';
import { LoadError } from '@shared/ui';
import { KindButtons, type KindButton } from '@shared/valuables/kind-buttons/kind-buttons';
import {
  givenShelf,
  type ValuableEntry,
  type ValuableShelf,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { ValuableQuickAdd } from '@shared/valuables/valuable-quick-add/valuable-quick-add';
import { injectPriceBoard } from '../price-board';
import { trayKindOf } from '../sale-draft';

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
 * basket, so every tap is seen landing in it. A button with no tray — a card, a wire, which
 * `trayKindOf` names — is handed back to the caller, which opens the dialog those always need.</p>
 *
 * <p><b>The prices come with the basket's rate lock.</b> Its side of the board is asked on that
 * lock while a tray is open — and only then, see `injectPriceBoard` — so a tap adds its line at once
 * and at a price the fiş will be sealed on. Each entry leaves with the board's price attached; what
 * to do with one that has none — the lock still on its way, or lapsed, or nothing quoting it — is
 * the basket's decision, not this one's.</p>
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

  /**
   * Whether a substance may join the fiş at all. Asked as its button is pressed, so a silver tray
   * never opens on a gold fiş; the caller says why.
   */
  readonly admits = input.required<(kind: ValuableKind) => boolean>();

  /**
   * The basket's live rate lock, or null while it has none. The tiles are priced on it — see
   * `injectPriceBoard`.
   */
  readonly rateLockId = input.required<string | null>();

  /**
   * Whether this basket's tray is on screen at all. False while a phone shows the other basket in
   * its place: the two take turns behind a switch there, and the one switched away from stays
   * mounted with its tray as it was left.
   *
   * <p>A tray nobody can see needs no price. Left open and switched away from, it used to have its
   * board read on every lock the other basket's trays took; it is asked when the seller switches
   * back to it, if the lock has changed since.</p>
   */
  readonly onScreen = input(true);

  readonly entered = output<PricedEntry>();

  /** A button with no tray — the caller opens the dialog it needs. */
  readonly dialogPicked = output<T>();

  /**
   * A tray has just opened: tiles with prices on them are about to be on screen, and a tap on one
   * puts that price in the basket. The tray is the line dialog's successor, so this is the moment
   * the caller prices the basket — on an empty one, the moment it takes its lock.
   *
   * <p>Not said again as the tray moves to another kind. The board already on hand prices every
   * kind, so the move shows no price that was not already here.</p>
   */
  readonly opened = output<void>();

  /** The server no longer knows the lock the tiles were priced on. */
  readonly lockRefused = output<string>();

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

    return open === null ? null : trayKindOf(open);
  });

  /**
   * The tiles the open button offers. What the shop takes in is of any karat; what it hands over is gold
   * at 24 ayar alone — the giving side's shelf is gram altın, see `givenShelf`.
   */
  protected readonly openShelf = computed<ValuableShelf | null>(() => {
    const kind = this.openKind();

    if (kind === null) return null;

    return this.side() === 'Sell' ? givenShelf(kind) : kind;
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
    active: computed(() => this.onScreen() && this.openKind() !== null),
    rateLockId: this.rateLockId,
    lockRefused: (rateLockId) => this.lockRefused.emit(rateLockId),
  });

  protected pick(kind: T): void {
    if (this.open() === kind) {
      this.open.set(null);
      return;
    }

    const substance = trayKindOf(kind);

    if (substance === null) {
      this.dialogPicked.emit(kind);
      return;
    }

    if (!this.admits()(substance)) return;

    // Said before the tiles are drawn, and only as a tray opens — see `opened`.
    if (this.open() === null) this.opened.emit();
    this.open.set(kind);
  }

  protected enter(entry: ValuableEntry): void {
    this.entered.emit({ entry, price: this.board.priceOf(entry.ref) });
  }
}
