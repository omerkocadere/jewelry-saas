import { Component, computed, inject, input } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { Karat, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { SETTLEMENT_UNITS_VALUED_IN_HAS } from '@shared/money';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import {
  GoldCoinCatalog,
  kindOfShelf,
  needsCoin,
  needsCurrency,
  needsPurity,
  purityOptionsFor,
  type ValuableRef,
  type ValuableShelf,
  type ValuableStock,
} from '@shared/valuables/valuable';

/** One row of a `p-select`: what it picks, what it says, and whether it may be chosen at all. */
interface PickerOption<T> {
  readonly value: T;
  readonly label: string;
  readonly disabled: boolean;
}

/**
 * The one detail a valuable of a known kind still needs — which currency, which coin, which karat.
 *
 * <p>For the POS dialogs, where the kind is the button the seller already pressed and is not a field of
 * the form at all. A screen that asks for the kind too uses the vaults' single list instead, which
 * offers every valuable whole and so cannot land on a karat the kind does not have.</p>
 *
 * <p>{@link shelf} is a plain value rather than a field: the kind is the caller's own model, which it
 * already holds, and introspecting a bound field to recover a value the parent has in hand is
 * indirection for nothing.</p>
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
  protected readonly t = injectT();

  readonly currency = input.required<Field<SettlementUnit>>();
  readonly purity = input.required<Field<Karat>>();
  readonly goldCoinId = input.required<Field<number | null>>();

  /**
   * The shelf the seller pressed — what decides which detail is asked. The giving side passes
   * `givenShelf(kind)`, so gold is offered at gram altın's karat alone.
   */
  readonly shelf = input.required<ValuableShelf>();

  /**
   * What is on hand, when the caller is spending rather than receiving. An option this cannot cover is
   * shown greyed and renamed "kasada yok" instead of being offered.
   *
   * <p><b>Optional, and absence is the instruction.</b> Only the sell side passes one: money and metal
   * coming <i>in</i> are never limited by what the drawer already holds. A picker handed a stock it
   * should not have would refuse exactly the rows the buying side is for.</p>
   *
   * <p>Disabled rather than dropped, because a seller who cannot find Reşat in the list has no way to
   * tell an empty drawer from a broken screen. The row stays, and it says which.</p>
   */
  readonly stock = input<ValuableStock>();

  /** Distinguishes this picker's inputs when a screen shows more than one. */
  readonly idPrefix = input('valuable');

  private readonly kind = computed(() => kindOfShelf(this.shelf()));

  protected readonly needsCurrency = computed(() => needsCurrency(this.kind()));
  protected readonly needsCoin = computed(() => needsCoin(this.kind()));
  protected readonly needsPurity = computed(() => needsPurity(this.kind()));

  /** The money a drawer can value — see `valuablesOf`, which offers cash from the same list. */
  protected readonly currencyOptions = computed(() =>
    SETTLEMENT_UNITS_VALUED_IN_HAS.map((value) =>
      this.gateOnStock(value, this.t(`settlementUnit.${value}`), {
        kind: 'Cash',
        currency: value,
        purity: null,
        goldCoinId: null,
      }),
    ),
  );

  protected readonly purityOptions = computed(() => {
    const kind = this.kind();

    return purityOptionsFor(this.shelf()).map((value) =>
      this.gateOnStock(value, value, { kind, currency: null, purity: value, goldCoinId: null }),
    );
  });

  // selectableCoins, not coins: a coin the tenant has switched off must still resolve its name on an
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
