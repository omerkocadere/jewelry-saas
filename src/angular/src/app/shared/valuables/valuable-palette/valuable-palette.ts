import { Component, computed, inject, input, linkedSignal, LOCALE_ID, output } from '@angular/core';
import type { DisplayCurrency, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { formatMoney } from '@shared/money';
import { ButtonDirective } from 'primeng/button';
import {
  formatUnitPrice,
  GoldCoinCatalog,
  isCountedInPieces,
  isPricedAtPar,
  isSameValuable,
  needsPurity,
  NO_STOCK,
  ValuableNamer,
  valuablesOf,
  type ValuablePrices,
  type ValuableRef,
  type ValuableStock,
} from '../valuable';
import { valuableKey } from '../valuable-key';
import { paletteTiles, type PaletteTile } from './palette-tiles';

/** One tile as the template draws it — every string already formatted. */
interface TileView {
  readonly key: string;
  readonly ref: ValuableRef;
  /** What the tile is called: the karat for metal ("22K"), the name for a coin or a currency. */
  readonly title: string;
  /**
   * Everything the tile says, for a screen reader — "22K Gram Altın, ₺6.400,00/gr, Kasada 20,00 gr,
   * 5,00 gr eklendi" — where the eye reads a title, a price, a count beside a drawer icon and a badge.
   */
  readonly name: string;
  readonly price: string | null;
  /** What the drawer can still give, in its own unit — "14 adet", beside the drawer icon. */
  readonly onHand: string | null;
  /** How much the list already holds — zero draws no badge. */
  readonly added: number;
  /** The badge's figure for pieces; a weight or an amount wears a tick instead. */
  readonly badge: string | null;
  readonly marked: boolean;
  readonly disabled: boolean;
}

/**
 * One kind's valuables as tiles to tap — the shared answer to "which valuable".
 *
 * <p><b>Why tiles.</b> The same question was asked three ways across the app: a kind button and then a
 * select of coins or karats on the counter, one long grouped select in the drawer dialogs, and a
 * default karat hidden inside a list either way. A jeweler thinks of "Yeni Çeyrek" and "22 ayar" as
 * things, and a thing on screen is one tap; a thing inside a select is three.</p>
 *
 * <p><b>No default karat, and that is deliberate.</b> The dialogs open gold on 24K because a default
 * that is wrong is wrong invisibly — a 14K chain booked at 22K looks exactly like one booked right.
 * Here every hallmark is its own tile, so nothing is pre-chosen and 22K is still a single tap.</p>
 *
 * <p>Presentation only: which facts to show — what is on hand, what one costs, what the list already
 * holds — come from the screen, and a tap is reported, never acted on. {@link ValuableQuickAdd} is the
 * piece that turns a tap into an entry.</p>
 */
@Component({
  selector: 'app-valuable-palette',
  imports: [ButtonDirective],
  templateUrl: './valuable-palette.html',
  // A container, so the columns follow the tray's width rather than the window's.
  host: { class: '@container flex flex-col' },
  styles: `
    /* The badge re-enters on every change of its count, so each tap is answered on the tile the
       thumb is still on. Short and small: it confirms, it does not perform. */
    @keyframes palette-bump {
      0% {
        transform: scale(0.6);
      }
      60% {
        transform: scale(1.18);
      }
      100% {
        transform: scale(1);
      }
    }

    .palette-bump {
      animation: palette-bump 220ms ease-out;
    }

    @media (prefers-reduced-motion: reduce) {
      .palette-bump {
        animation: none;
      }
    }
  `,
})
export class ValuablePalette {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly kind = input.required<ValuableKind>();

  /**
   * Whether the tiles are what a fiş hands over — the counter's giving side. Gold then has the one tile,
   * gram altın: see `purityOptionsFor`. Off on every taking screen and every drawer dialog, where gold
   * comes and goes at any karat.
   */
  readonly handedOut = input(false);

  /**
   * What can still be given — pass it only on a screen that is spending. Absent, nothing is greyed
   * and nothing folded away: what a drawer receives is never bounded by what it already holds.
   */
  readonly stock = input<ValuableStock | null>(null);

  /**
   * What the list this palette feeds already holds, drawn as a badge on each tile — nothing, on a
   * screen that keeps no tally.
   */
  readonly added = input<ValuableStock>(NO_STOCK);

  /**
   * What the line a typed weight or amount replaces holds, where that is not the whole of
   * {@link added} — see `PaletteFacts.replaces`. Null on a list of one line per valuable.
   */
  readonly replaces = input<ValuableStock | null>(null);

  /** One unit's price — only on a screen that prices, in {@link currency}. */
  readonly prices = input<ValuablePrices | null>(null);

  /** The money prices are quoted in, and what "at par" means for a cash tile. */
  readonly currency = input<DisplayCurrency>('TRY');

  /** The one valuable a single-pick screen has chosen, marked as pressed. */
  readonly selected = input<ValuableRef | null>(null);

  readonly picked = output<ValuableRef>();

  private readonly tiles = computed(() =>
    paletteTiles(valuablesOf(this.kind(), this.catalog.selectableCoins(), this.handedOut()), {
      stock: this.stock(),
      added: this.added(),
      replaces: this.replaces() ?? this.added(),
      prices: this.prices(),
    }),
  );

  /** Closed again whenever the tray moves to another kind. */
  protected readonly showHidden = linkedSignal({ source: this.kind, computation: () => false });

  protected readonly hiddenCount = computed(() => this.tiles().hidden.length);

  protected readonly views = computed(() => {
    const { shown, hidden } = this.tiles();

    return (this.showHidden() ? [...shown, ...hidden] : shown).map((tile) => this.view(tile));
  });

  private view(tile: PaletteTile): TileView {
    const { ref } = tile;
    const label = this.namer.label(ref);
    const selected = this.selected();
    const price = this.priceLabel(tile);
    const onHand = tile.onHand === null ? null : this.namer.quantity(ref, Math.max(tile.onHand, 0));

    return {
      key: valuableKey(ref),
      ref,
      title: needsPurity(ref.kind) && ref.purity ? ref.purity : label,
      name: [
        label,
        price,
        onHand === null ? null : this.t('valuable.palette.onHand', { quantity: onHand }),
        tile.added > 0
          ? this.t('valuable.palette.added', { quantity: this.namer.quantity(ref, tile.added) })
          : null,
      ]
        .filter((part) => part !== null)
        .join(', '),
      price,
      onHand,
      added: tile.added,
      badge: isCountedInPieces(ref.kind) ? `${tile.added}` : null,
      marked: tile.added > 0 || (selected !== null && isSameValuable(selected, ref)),
      disabled: tile.disabled,
    };
  }

  /**
   * One unit's price, per gram where the unit is a gram — "₺6.400,00/gr", so a bar's figure is never
   * read as the day's has rate. Nothing for money at par, whose price is its face; "fiyat yok" where a
   * pricing screen has no quote, so the seller knows the tap will ask them for one.
   *
   * <p><b>A coin's tile drops the "/adet"</b> the basket prints: the tile is one coin, so the figure on
   * it is already the price of one — the per-gram reading is the one a weight needs spelled out.</p>
   */
  private priceLabel(tile: PaletteTile): string | null {
    if (
      this.prices() === null ||
      isPricedAtPar(tile.ref.kind, tile.ref.currency, this.currency())
    ) {
      return null;
    }

    if (tile.price === null) return this.t('valuable.palette.noPrice');

    return isCountedInPieces(tile.ref.kind)
      ? formatMoney(tile.price, this.locale, this.currency())
      : formatUnitPrice(tile.price, tile.ref.kind, this.currency(), this.locale, this.t);
  }
}
