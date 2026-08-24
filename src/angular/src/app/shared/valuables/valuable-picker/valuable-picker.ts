import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { SETTLEMENT_UNITS } from '@shared/valuables/settlement';
import {
  GOLD_KARATS,
  GoldCoinCatalog,
  needsCoin,
  needsCurrency,
  needsPurity,
  SILVER_KARATS,
  VALUABLE_KINDS,
} from '@shared/valuables/valuable';

/** The currencies cash can be. A metal unit is not a banknote. */
const CASH_CURRENCIES = SETTLEMENT_UNITS.filter(
  (u) => u !== 'PureGoldGram' && u !== 'PureSilverGram',
);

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
   * <p>Omitted by the POS tender dialog, where the kind is the icon the seller already pressed and is
   * not a field of the form at all. Absence <i>is</i> the instruction — a separate `showKind` flag
   * could be set while no field was bound, or a field bound while the flag was off, and neither
   * mistake shows up until the screen is open.</p>
   */
  readonly kind = input<Field<ValuableKind>>();
  readonly currency = input.required<Field<SettlementUnit>>();
  readonly purity = input.required<Field<Karat>>();
  readonly goldCoinId = input.required<Field<number | null>>();

  /** The kind currently chosen — what decides which second step is shown. */
  readonly selectedKind = input.required<ValuableKind>();

  /** Narrows the first step. A count sheet offers everything; a screen that only moves metal does not. */
  readonly kinds = input<readonly ValuableKind[]>(VALUABLE_KINDS);

  /** Distinguishes this picker's inputs when a screen shows more than one. */
  readonly idPrefix = input('valuable');

  protected readonly needsCurrency = computed(() => needsCurrency(this.selectedKind()));
  protected readonly needsCoin = computed(() => needsCoin(this.selectedKind()));
  protected readonly needsPurity = computed(() => needsPurity(this.selectedKind()));

  /**
   * The first step's options, A–Z by the label on screen.
   *
   * Collated rather than sorted on {@link VALUABLE_KINDS}: alphabetical is a different order in each
   * language, and `localeCompare` puts ç, ğ, ı, ö, ş, ü beside their bare forms the way a Turkish
   * reader expects rather than after z. Matches the POS tender buttons, which sort the same way.
   */
  protected readonly kindOptions = computed(() => {
    const collator = new Intl.Collator(this.locale);
    return this.kinds()
      .map((value) => ({ value, label: this.t(`valuable.kind.${value}`) }))
      .sort((a, b) => collator.compare(a.label, b.label));
  });

  protected readonly currencyOptions = computed(() =>
    CASH_CURRENCIES.map((value) => ({ value, label: this.t(`settlementUnit.${value}`) })),
  );

  protected readonly purityOptions = computed(() => {
    const karats = this.selectedKind() === 'ScrapSilver' ? SILVER_KARATS : GOLD_KARATS;

    return karats.map((value) => ({ value, label: value }));
  });

  // selectableCoins, not coins: a coin the shop has switched off must still resolve its name on an
  // existing drawer row, but offering it here would book a new one against a price nobody quotes.
  protected readonly coinOptions = computed(() =>
    this.catalog
      .selectableCoins()
      .map((coin) => ({ value: coin.id, label: this.t(`goldCoin.${coin.code}`) })),
  );
}
