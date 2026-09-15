import { Component, computed, effect, inject, input, untracked, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { isPriceableCurrency, SETTLEMENT_UNITS } from '@shared/money';
import {
  defaultPurity,
  GoldCoinCatalog,
  needsCoin,
  needsCurrency,
  needsPurity,
  purityOptionsFor,
  VALUABLE_KINDS,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';

/**
 * The currencies cash can be. A metal unit is not a banknote, and sterling is not a drawer's money:
 * nothing prices it in has, so a sterling cash line is refused wherever it is chosen — see
 * {@link isPriceableCurrency}. Listing it here only put the refusal one tap after the choice.
 */
const CASH_CURRENCIES = SETTLEMENT_UNITS.filter(isPriceableCurrency);

/** One row of a `p-select`: what it picks, what it says, and whether it may be chosen at all. */
interface PickerOption<T> {
  readonly value: T;
  readonly label: string;
  readonly disabled: boolean;
}

/**
 * Picks a valuable in two steps — kind, then the one detail that kind needs.
 *
 * <p>Two steps rather than one list because at 375 px a flat list of every currency, karat and coin is
 * a list nobody can hit with a thumb. And because a flat list would have to offer 22-karat lira, which
 * is not a thing: the second step exists to make the invalid combinations unreachable rather than
 * merely refused.</p>
 *
 * <p>{@link selectedKind} is a plain value rather than something read back out of {@link kind}: the
 * branching is the caller's own model, which it already holds, and introspecting a bound field to
 * recover a value the parent has in hand is indirection for nothing.</p>
 *
 * <p>Pass {@link stock} on a screen that is spending, and the same principle extends to quantity: a
 * coin the drawer does not hold becomes unreachable rather than refused four fields later.</p>
 */
@Component({
  selector: 'app-valuable-picker',
  imports: [FloatLabel, Select, SIGNAL_FORM],
  templateUrl: './valuable-picker.html',
})
export class ValuablePicker {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /**
   * The kind field, when the caller wants the first step asked.
   *
   * <p>Omitted by both POS dialogs, where the kind is the button the seller already pressed and is not
   * a field of the form at all. Absence <i>is</i> the instruction — a separate `showKind` flag could be
   * set while no field was bound, or a field bound while the flag was off, and neither mistake shows
   * up until the screen is open.</p>
   */
  readonly kind = input<Field<ValuableKind>>();
  readonly currency = input.required<Field<SettlementUnit>>();
  readonly purity = input.required<Field<Karat>>();
  readonly goldCoinId = input.required<Field<number | null>>();

  /** The kind currently chosen — what decides which second step is shown. */
  readonly selectedKind = input.required<ValuableKind>();

  /** Narrows the first step. A count sheet offers everything; a screen that only moves metal does not. */
  readonly kinds = input<readonly ValuableKind[]>(VALUABLE_KINDS);

  /**
   * What is on hand, when the caller is spending rather than receiving. An option this cannot cover is
   * shown greyed and renamed "kasada yok" instead of being offered.
   *
   * <p><b>Optional, and absence is the instruction.</b> Only the sell side passes one: money and metal
   * coming <i>in</i> are never limited by what the drawer already holds, and a count sheet exists
   * precisely to record the two çeyrek the book does not know about. A picker handed a stock it should
   * not have would refuse exactly the rows those screens are for.</p>
   *
   * <p>Disabled rather than dropped, because a seller who cannot find Reşat in the list has no way to
   * tell an empty drawer from a broken screen. The row stays, and it says which.</p>
   */
  readonly stock = input<ValuableStock>();

  /** Distinguishes this picker's inputs when a screen shows more than one. */
  readonly idPrefix = input('valuable');

  constructor() {
    // The karat follows the kind. A seller who picks "Gram Altın" has already said 24K, and carrying
    // the previous kind's karat over is how a bar came up quoted at 22K — or worse, how a silver bar
    // came up at 22K, which is not a hallmark it has and which the backend answers with a 400 after
    // the rest of the form is filled in.
    //
    // Deliberately not "only when the carried-over karat is invalid": 22K is a hallmark a bar can be,
    // so that test would have left this bug exactly where it was.
    let previous: ValuableKind | null = null;

    effect(() => {
      // Only where this picker owns the kind select — absence is the instruction, the same rule
      // {@link kind} states. Where the caller fixes the kind from outside, a change in
      // `selectedKind` is not the seller changing their mind: it is a POS dialog reopening on a
      // different row, having reported some other kind while it was closed. The reset then fired
      // on a transition nobody made, and a 22K hurda opened for editing came back 24K — priced
      // 0,095 milyem too high, with nothing on screen saying it had moved. Those two callers
      // re-seed the karat themselves on every open, from the row or from the kind, so there was
      // never anything here for this to do.
      if (this.kind() === undefined) return;

      const kind = this.selectedKind();
      const seen = previous;
      previous = kind;

      // Skipped on the first run so a dialog opened on a saved row keeps the karat it was saved with;
      // seeding the right one at open is the caller's job — see `defaultPurity`.
      if (seen === null || seen === kind || !needsPurity(kind)) return;

      untracked(() => this.purity()().value.set(defaultPurity(kind)));
    });
  }

  protected readonly needsCurrency = computed(() => needsCurrency(this.selectedKind()));
  protected readonly needsCoin = computed(() => needsCoin(this.selectedKind()));
  protected readonly needsPurity = computed(() => needsPurity(this.selectedKind()));

  /**
   * The first step's options, A–Z by the label on screen.
   *
   * Collated rather than sorted on {@link VALUABLE_KINDS}: alphabetical is a different order in each
   * language, and `localeCompare` puts ç, ğ, ı, ö, ş, ü beside their bare forms the way a Turkish
   * reader expects rather than after z. Matches the POS kind buttons, which sort the same way.
   *
   * Never gated on {@link stock}: a kind holds many valuables, and "the drawer has no 24K scrap" is
   * not "the drawer has no scrap". The caller that owns the kind — the POS counter's button grid —
   * decides that, because only it knows the whole family.
   */
  protected readonly kindOptions = computed(() => {
    const collator = new Intl.Collator(this.locale);

    return this.kinds()
      .map((value) => ({ value, label: this.t(`valuable.kind.${value}`), disabled: false }))
      .sort((a, b) => collator.compare(a.label, b.label));
  });

  protected readonly currencyOptions = computed(() =>
    CASH_CURRENCIES.map((value) =>
      this.gateOnStock(value, this.t(`settlementUnit.${value}`), {
        kind: 'Cash',
        currency: value,
        purity: null,
        goldCoinId: null,
      }),
    ),
  );

  protected readonly purityOptions = computed(() => {
    const kind = this.selectedKind();

    return purityOptionsFor(kind).map((value) =>
      this.gateOnStock(value, value, { kind, currency: null, purity: value, goldCoinId: null }),
    );
  });

  // selectableCoins, not coins: a coin the shop has switched off must still resolve its name on an
  // existing drawer row, but offering it here would book a new one against a price nobody quotes.
  protected readonly coinOptions = computed(() =>
    this.catalog.selectableCoins().map((coin) =>
      this.gateOnStock(coin.id, this.t(`goldCoin.${coin.code}`), {
        kind: 'GoldCoin',
        currency: null,
        purity: null,
        goldCoinId: coin.id,
      }),
    ),
  );

  /**
   * Turns one option into a row, greyed and renamed when {@link stock} cannot cover it.
   *
   * The suffix rides on the label rather than a `#item` template, so it survives into the closed
   * select too: a dialog that opens on a karat the drawer is out of says so on the control itself,
   * without anyone opening it.
   */
  private gateOnStock<T>(value: T, label: string, ref: ValuableRef): PickerOption<T> {
    const stock = this.stock();

    if (!stock || stock.quantityOf(ref) > 0) return { value, label, disabled: false };

    return { value, label: `${label} — ${this.t('valuable.notInVault')}`, disabled: true };
  }
}
