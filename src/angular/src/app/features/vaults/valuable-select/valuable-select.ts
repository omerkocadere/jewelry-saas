import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import {
  CASH_CURRENCIES,
  GoldCoinCatalog,
  kindIcon,
  kindTone,
  purityOptionsFor,
  VALUABLE_KINDS,
  type ValuableRef,
  ValuableNamer,
  valuableRefOf,
} from '@shared/valuables/valuable';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { type ValuableKey, valuableKey } from './valuable-key';

/** One kind's valuables, under the kind's own name. */
interface ValuableGroup {
  readonly label: string;
  readonly icon: string;
  readonly tone: string;
  readonly items: readonly { readonly value: ValuableKey; readonly label: string }[];
}

/**
 * Every valuable a drawer can hold, in one list — grouped by kind, and searchable.
 *
 * <p><b>One list rather than a kind and then a detail.</b> A jeweler entering "3 çeyrek, 10 yarım,
 * 2 tam" thinks of each as one thing, and two selects per valuable made every line two decisions. The
 * list is long — every currency, coin and karat — so it groups under the kinds and takes a search: typing
 * "çey" is quicker than scrolling at 375 px.</p>
 *
 * <p><b>Each option is a whole valuable</b> (see {@link ValuableKey}), labelled the way the drawer's
 * own screens name it — "22K Hurda Altın", "Yeni Çeyrek", "Dolar" — so the closed select says exactly
 * what was picked, and 22K scrap cannot be mistaken for a 22K bar.</p>
 *
 * <p>Groups are A–Z by the label on screen, as the POS kind buttons are, collated so ç, ğ, ı, ö, ş, ü
 * sit beside their bare forms the way a Turkish reader expects.</p>
 */
@Component({
  selector: 'app-valuable-select',
  imports: [FloatLabel, Select, SIGNAL_FORM],
  templateUrl: './valuable-select.html',
})
export class ValuableSelect {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** The picked valuable, or null while nothing is. */
  readonly field = input.required<Field<ValuableKey | null>>();

  /** Distinguishes this select's input when a screen shows more than one. */
  readonly idPrefix = input('valuable');

  protected readonly groups = computed<ValuableGroup[]>(() => {
    const collator = new Intl.Collator(this.locale);

    return VALUABLE_KINDS.map((kind) => ({
      label: this.t(`valuable.kind.${kind}`),
      icon: kindIcon(kind),
      tone: kindTone(kind),
      items: this.valuablesOf(kind).map((ref) => ({
        value: valuableKey(ref),
        label: this.namer.label(ref),
      })),
    }))
      .filter((group) => group.items.length > 0)
      .sort((a, b) => collator.compare(a.label, b.label));
  });

  /**
   * What one kind can be. `selectableCoins`, not every coin: a coin the shop has switched off must
   * still name an old drawer row, but offering it here would book a new one nobody quotes.
   */
  private valuablesOf(kind: ValuableKind): ValuableRef[] {
    switch (kind) {
      case 'Cash':
        return CASH_CURRENCIES.map((currency) => valuableRefOf(kind, { currency }));
      case 'GoldCoin':
        return this.catalog.selectableCoins().map((coin) => valuableRefOf(kind, { goldCoinId: coin.id }));
      default:
        return purityOptionsFor(kind).map((purity) => valuableRefOf(kind, { purity }));
    }
  }
}
