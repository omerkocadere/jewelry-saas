import { Component, computed, inject, input, LOCALE_ID } from '@angular/core';
import type { Field } from '@angular/forms/signals';
import type { DisplayCurrency, PriceBasis, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SellerLimits } from '../seller-limits';
import { SIGNAL_FORM } from '@shared/forms';
import { roundAwayFromZero, SettlementPipe, UNIT_PRICE_DECIMALS } from '@shared/money';
import { LoadError } from '@shared/ui';
import { formatUnitPrice, injectQuantityInput } from '@shared/valuables/valuable';
import { priceLine, round } from '../sale-draft';
import type { ValuableQuote } from '../valuable-quote';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { SelectButton } from 'primeng/selectbutton';

/**
 * What the line's fields read of its quote: the four readings said under the price box, the market
 * figure behind the price, the tenant's own figure the line is measured against, and the way to ask
 * again. Each is `ValuableQuote`'s own member, and says what it means there.
 *
 * <p>Narrower than the quote on purpose. The label a line is saved with is the dialog's to read,
 * not these fields'.</p>
 */
export type LineQuote = Pick<
  ValuableQuote,
  'pricedAtPar' | 'rate' | 'isQuoting' | 'isLapsed' | 'failed' | 'standardUnitPrice' | 'retry'
>;

/** What a line is being measured against, and what the counter has put in the box. */
export interface StandardAgainstInput {
  /** What one unit is worth at the tenant's own rates, or null when nothing quotes it. */
  readonly unitPrice: number | null;
  readonly quantity: number | null;
  /** The line's money as the box currently reads, or null while the box is empty. */
  readonly agreed: number | null;
  /** Whether the box means the whole line rather than one unit. */
  readonly isLot: boolean;
  /** True when the tenant is taking this in rather than handing it out — the gain's sign. */
  readonly buying: boolean;
}

/**
 * The tenant's own money for a line, the gap the counter agreed instead, and the figure a tap puts
 * back in the box — or `null` when there is nothing to say.
 *
 * <p>Null while the box already holds it, which is the ordinary case and the one where printing
 * anything would be noise. Null too when there is no quantity or no quote: a line price offered
 * against no quantity is a number invented out of half a line.</p>
 *
 * <p><b>Answered over an empty box.</b> `agreed` is null there, so there is no gain to state and
 * every reason to still offer the way back: clearing the price marks the field dirty, a dirty field
 * is never refilled from the feed, and without this the tenant's own number was unreachable short of
 * closing the dialog and starting the line again.</p>
 *
 * <p>The tenant's own figure is always a <i>rate</i> times a quantity, whatever basis the counter
 * settled on: a milyem is a price per gram and never a price for the lot. `offer` is that same money
 * said the way the box means it — the lot's total under `Lot`, one unit's price under `PerUnit` — so
 * a tap makes the printed figure come true rather than merely near.</p>
 *
 * <p>The <b>sign is read from the seller's side of the counter</b>: taking metal in for less than it
 * is worth is a gain, letting it go for less is a loss, and the two are the same subtraction with
 * the operands swapped.</p>
 */
export function standardAgainst({
  unitPrice,
  quantity,
  agreed,
  isLot,
  buying,
}: StandardAgainstInput): { standard: number; gain: number | null; offer: number } | null {
  if (unitPrice === null || quantity === null || quantity <= 0) return null;

  const standard = priceLine('PerUnit', quantity, unitPrice).amount;

  if (agreed === standard) return null;

  return {
    standard,
    gain: agreed === null ? null : buying ? standard - agreed : agreed - standard,
    offer: isLot ? standard : unitPrice,
  };
}

/**
 * How much, and at what price — the two numbers every POS line comes down to.
 *
 * <p>Both dialogs asked for them with their own copy of this markup, so the same fix had to be made
 * twice on the same afternoon and the unit they count in could drift apart. What the quantity is
 * called ("gram", "adet", "$") and how many decimals it takes both follow from the kind, and that
 * rule has one home.</p>
 *
 * <p><b>One price box, and the seller says which figure it is.</b> A jeweler settles a line either
 * way — "gramını 3.850'den" or "bu partiye 10.000" — and both are ordinary. There used to be two
 * editable boxes, a unit price and a total, with the total quietly dividing itself back into the
 * price on blur; the seller could not tell which one the fiş would believe, and the answer was always
 * the price. A lot of 2,60 gr agreed at 10.000 reached the document as 9.999,99, and the lost kuruş
 * turned up on whichever line was filled next.</p>
 *
 * <p>So the basis is a control rather than a guess. <b>The highlighted row is always the line's
 * money</b>, whichever figure was typed: it is the number the basket adds and the customer pays, and
 * a row that switched to the unit price under `Lot` put a per-gram figure where the seller reads the
 * total. Under `Lot` the unit price the lot works out at is printed under the box instead, beside the
 * market rate it is argued against. It is an explanation and need not multiply back — see
 * `LinePricing`, which owns the arithmetic on both sides of the wire.</p>
 *
 * <p><b>Every box here says what it is denominated in.</b> The price is the document's money and the
 * quantity of a cash line is the banknote's, and the two are routinely different — 100 $ at 41,20 ₺.
 * `mode="currency"` is what PrimeNG's InputNumber offers for exactly this, and it places the symbol
 * where each locale puts it.</p>
 *
 * <p><b>The price disappears for money in the document's own currency.</b> A lira against a lira has
 * no rate, so a field that could only ever read 1,00 is one more thing to read and one more thing to
 * mistype — and with it goes the basis, which has nothing left to choose between.</p>
 */
@Component({
  selector: 'app-valuable-line-fields',
  imports: [FloatLabel, InputNumber, LoadError, SelectButton, SettlementPipe, SIGNAL_FORM],
  templateUrl: './valuable-line-fields.html',
})
export class ValuableLineFields {
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  readonly quantity = input.required<Field<number | null>>();

  /** Which figure {@link price} is. Hidden and irrelevant for money priced at par. */
  readonly basis = input.required<Field<PriceBasis>>();

  /** The one figure the seller types: a unit price, or the whole line's money. */
  readonly price = input.required<Field<number | null>>();

  /** What is being counted — it decides the unit, the decimals, and nothing else here. */
  readonly kind = input.required<ValuableKind>();

  /** The money the document is written in: what the price is quoted in, and what the rate is. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * What the *quantity* counts, when the line is cash — the banknote's own currency, which is the
   * one thing on this form that is not the document's.
   *
   * <p>Ignored for every other kind: a gram is a gram and a çeyrek is a çeyrek, and both are named
   * by {@link kind} alone. Null is the honest value while a cash line has no currency picked yet.</p>
   */
  readonly quantityUnit = input<SettlementUnit | null>(null);

  /**
   * The line's quote — what `injectValuableQuote` answered the dialog with, handed on as it is.
   *
   * <p><b>One object of signals, not its members bound one by one.</b> Both dialogs spelled the
   * same seven bindings off the one quote they hold — six inputs and an output for its retry — and
   * a reading added to the quote had three places to be threaded through before it was drawn.
   * {@link LineQuote} names what is read here, so a spec builds one from seven signals and these
   * fields lean on nothing else of a quote.</p>
   *
   * <p><b>What stands under the price box is the quote's four readings, and never two at a
   * time</b>: a price on its way, a lock that has run out — said in place of the outage sentence,
   * which asks for a price typed by hand when the answer is a new lock — a price that could not be
   * read, said as that with the way to ask again, and, none of those, the market figure or the
   * plain fact that nothing quotes this. Par money hides the price altogether.</p>
   *
   * <p><b>The tenant's own figure for one unit is read here too</b>, and not in a note component of
   * its own, because both dialogs already share this one: the sell side asks the same question
   * from the other end — a çeyrek let go under the tenant's asking price loses exactly what a hurda
   * taken under its milyem gains.</p>
   */
  readonly quote = input.required<LineQuote>();

  /**
   * True when the tenant is taking this in rather than handing it out.
   *
   * <p>Only the gain's sign depends on it, and only that. Getting it wrong would print a hurda bought
   * cheaply as a loss — a figure that looks like a mistake in the arithmetic rather than in the flag,
   * which is why it is stated rather than inferred from the kind.</p>
   */
  readonly buying = input(false);

  /**
   * What the drawer can still give out, already formatted in this kind's own unit — "3 adet",
   * "14,20 gr", "12.400,00 ₺". Printed under the quantity, which is the number it caps.
   *
   * <p>Null on the buy side, and that is the whole rule: what the till <i>receives</i> is never
   * limited by what it already holds, so the tender dialog passes nothing and the line never
   * appears. Pre-formatted rather than a number, because only the caller knows which valuable is
   * being counted and therefore whether "3" means pieces, grams or lira.</p>
   */
  readonly onHand = input<string | null>(null);

  /** Distinguishes these inputs when a screen shows more than one line form. */
  readonly idPrefix = input('line');

  /**
   * Whether to print the figure the line resolves to.
   *
   * <p>On by default, and off for a card: there the bank takes its cut before the tenant sees the
   * money, so this row is neither of the two figures that matter and naming it "satır tutarı" would
   * name it after a number the fiş will not use. The card block prints the pair itself.</p>
   */
  readonly showTotal = input(true);

  /**
   * Everything the quantity box needs, from the one helper the drawer dialogs share.
   *
   * <p>Guarded on {@link isMetalUnit} as well as on the kind: `SettlementUnit` spans grams as well as
   * currencies, and `Intl.NumberFormat` throws a `RangeError` on "PureGoldGram" — thrown inside
   * change detection, which tears down the dialog rather than one field.</p>
   */
  protected readonly quantityInput = injectQuantityInput(this.kind, this.quantityUnit);

  // ── The row's own money ──────────────────────────────────────────────

  protected readonly basisOptions = computed(() =>
    (['PerUnit', 'Lot'] as const).map((value) => ({
      value,
      label: this.t(`sale.priceBasis.${value}`),
    })),
  );

  protected readonly isLot = computed(() => this.basis()().value() === 'Lot');

  /**
   * The places a unit price is typed to: a kur's four for money, the kuruş for a gram or a coin.
   *
   * <p>A lira on a dollar fiş is $0,0243; a box that stopped at two decimals could not take it, and
   * the till quoted $0,02. A gram of hurda is priced to the kuruş, and two more places there would
   * only invite a figure nobody negotiates in.</p>
   */
  private readonly unitPriceDigits = computed(() =>
    this.kind() === 'Cash' ? UNIT_PRICE_DECIMALS : 2,
  );

  /** The price box's places: a lot is money, whatever it is a lot of. */
  protected readonly priceDigits = computed(() => (this.isLot() ? 2 : this.unitPriceDigits()));

  /**
   * Re-states the price in what the new basis means, instead of letting the number change meaning
   * under the seller.
   *
   * <p>Tapping "Toplam" with 3.990 a gram in the box has to leave 10.374 in it — the same money said
   * the other way. Without this the line silently became "₺3.990 for 2,60 gram", a figure nobody
   * typed and nothing on screen disagreed with.</p>
   *
   * <p>Marked dirty because a converted figure came from one the counter negotiated:
   * {@link injectValuableQuote} fills a pristine price from the quote whenever its answer lands — a
   * lock arriving, a rate renewed — and that would write a unit price over this.</p>
   */
  protected convertPrice(basis: PriceBasis): void {
    const quantity = this.quantity()().value();
    const price = this.price()().value();

    // Nothing to convert with, and nothing to convert: an untouched line will be typed over anyway.
    if (quantity === null || price === null || quantity <= 0) return;

    this.price()().value.set(
      basis === 'Lot'
        ? round(price * quantity)
        : roundAwayFromZero(price / quantity, this.unitPriceDigits()),
    );
    this.price()().markAsDirty();
  }

  /**
   * The line's three figures, or null while either half is still missing.
   *
   * <p>Shares {@link priceLine} with the basket and, through it, the same rule the fiş will apply.
   * A dialog that rounded differently would show one number and add another, and the two are read
   * within a second of each other.</p>
   */
  protected readonly pricing = computed(() => {
    const quantity = this.quantity()().value();
    const price = this.price()().value();

    return quantity !== null && price !== null && quantity > 0
      ? priceLine(this.basis()().value(), quantity, price)
      : null;
  });

  /** What the line comes to, whichever figure the seller typed — the highlighted row. */
  protected readonly lineTotal = computed(() => this.pricing()?.amount ?? null);

  /**
   * One unit's price when the seller typed the lot's — "₺6.000,00/gr", spelled as the basket spells it
   * — or null under `PerUnit`, where the box already says it.
   *
   * <p>Read-only, because there is exactly one editable price. It is the only number on this form the
   * seller cannot work out in their head across a counter, and the one the market rate under it is
   * quoted in.</p>
   */
  protected readonly lotUnitPrice = computed(() => {
    const unitPrice = this.isLot() ? (this.pricing()?.unitPrice ?? null) : null;

    return unitPrice === null
      ? null
      : formatUnitPrice(unitPrice, this.kind(), this.currency(), this.locale, this.t);
  });

  /**
   * {@link standardAgainst}, read off this form.
   *
   * <p>Par money is the one case the rule itself does not know about and this does: money in the
   * fiş's own currency has its face for a standard, so there is never a gap and never anything to
   * offer. The price box is not even drawn for it.</p>
   */
  protected readonly standardValue = computed(() =>
    this.quote().pricedAtPar()
      ? null
      : standardAgainst({
          unitPrice: this.quote().standardUnitPrice(),
          quantity: this.quantity()().value(),
          // null is "the box is empty" — a state to offer a way out of rather than to price.
          agreed: this.pricing()?.amount ?? null,
          isLot: this.isLot(),
          buying: this.buying(),
        }),
  );

  /**
   * Puts the tenant's own figure back in the price box.
   *
   * <p>Marked dirty for the reason {@link convertPrice} gives, and for one more: an untouched price
   * is the quote's to fill whenever its answer lands, and under `Lot` what it would write is a unit
   * price into a box that means the whole line. Dirty also keeps this a one-shot — the counter
   * pressed a button to set a number, and a number that moved by itself afterwards would not be the
   * one they pressed for. The offer comes back the moment the tenant's own figure leaves it — a rate
   * renewed — which is this same block saying so again.</p>
   */
  protected useStandard(price: number): void {
    this.price()().value.set(price);
    this.price()().markAsDirty();
  }

  /**
   * What the tenant's own figure is called here — the same word the fiş uses under a hurda.
   *
   * <p>It was "Standart değer" on both sides, which is a third name for a thing already called
   * "Standart alışın" one screen later. The figure is not one concept anyway: buying, it is the most
   * the tenant will pay; selling, it is what its own board asks.</p>
   */
  protected readonly standardLabel = computed(() =>
    this.t(this.buying() ? 'sale.standardBuy' : 'sale.standardSell'),
  );

  private readonly limits = inject(SellerLimits);

  /**
   * The most this line may be taken in for, and whether the counter has gone past it.
   *
   * <p>Buying only. On the sell side the tenant's figure is the label and the limit is a floor, which
   * the product dialog owns — a valuable let go is priced off a live quote and has no label to be
   * under.</p>
   *
   * <p>Null for an owner, who has no limit, and null when nothing quotes the line: a limit derived
   * from a figure that is not there would be a number invented to constrain somebody.</p>
   */
  protected readonly ceiling = computed(() => {
    if (!this.buying() || this.quote().pricedAtPar()) return null;

    const standard = this.standardValue()?.standard;
    const limit = this.limits.ceilingOver(standard);

    if (limit === null) return null;

    return { limit, exceeded: (this.pricing()?.amount ?? 0) > limit };
  });
}
