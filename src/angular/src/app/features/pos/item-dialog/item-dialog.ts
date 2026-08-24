import { computed, inject, input, linkedSignal, model, output, Component } from '@angular/core';
import { form, maxLength, min, validate } from '@angular/forms/signals';
import type { DisplayCurrency, SettlementUnit, ValuableKind } from '@core/api/models';
import { injectT } from '@core/i18n';
import { requiredWhen, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { SettlementPipe } from '@shared/money';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import {
  defaultPurity,
  kindIcon,
  needsCoin,
  needsCurrency,
  ValuableNamer,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { kindLabelKey, lineTotalOf, type DraftItem } from '../shared/sale-draft';
import { ValuableLineFields } from '../shared/valuable-line-fields/valuable-line-fields';
import { injectValuableQuote } from '../shared/valuable-quote';

/**
 * Adds one unbarcoded line to what the till is handing out — a coin out of the drawer, a gram of
 * bullion, or notes given as change.
 *
 * <p>Barcoded stock does not come through here: it is scanned on the POS screen itself, which is how
 * a jeweler actually works. A dialog would put two taps between the scanner and the basket.</p>
 *
 * <p>The kind arrives from the button the seller pressed, so {@link ValuablePicker} is left with the
 * one detail that kind still needs — a coin to name, a karat, or which note.</p>
 *
 * <p>Pricing, refreshing and the par-money rule are not here: they are the same on both sides of the
 * counter and live in {@link injectValuableQuote}. What is here is what a <i>sale</i> line is.</p>
 */
@Component({
  selector: 'app-item-dialog',
  imports: [AppDialog, SettlementPipe, ValuableLineFields, ValuablePicker, SIGNAL_FORM],
  templateUrl: './item-dialog.html',
})
export class ItemDialog {
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /** What is being handed out, decided by the button rather than asked again inside the dialog. */
  readonly kind = input.required<ValuableKind>();
  readonly currency = input.required<DisplayCurrency>();

  /**
   * What the drawer can still hand out. Drives three things: which coins and karats the picker greys
   * out, the "kasada" line under the quantity, and the cap on the quantity itself.
   *
   * <p>Required here — unlike on {@link ValuablePicker}, where it is optional — because a sale line
   * always comes out of a drawer. There is no shape of this dialog that should be unbounded, which is
   * exactly what separates it from the tender dialog next door.</p>
   */
  readonly stock = input.required<ValuableStock>();

  readonly added = output<DraftItem>();

  /** The header wears the icon and the wording of the button that opened it. */
  protected readonly icon = kindIcon;
  protected readonly labelKey = kindLabelKey;

  private readonly draft = linkedSignal({
    // Re-seeded on both, not only on open: pressing a different kind while the dialog is up has to
    // reset the karat and the price, or a scrap line silently becomes a coin line at scrap's price.
    source: () => ({ visible: this.visible(), kind: this.kind() }),
    computation: () => ({
      currency: 'TRY' as SettlementUnit,
      purity: defaultPurity(this.kind()),
      goldCoinId: null as number | null,
      quantity: null as number | null,
      unitPrice: null as number | null,
      description: '',
    }),
  });

  protected readonly itemForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.quantity);
      requiredWhenTouched(path.unitPrice);

      min(path.quantity, 0.01);
      min(path.unitPrice, 0);
      maxLength(path.description, 500);

      // Gated on touched by `requiredWhen` — see its docblock; PrimeNG paints p-invalid from
      // invalid(), so a bare conditional validate reddens the select the moment the dialog opens.
      requiredWhen(path.goldCoinId, () => needsCoin(this.kind()), 'coinRequired');

      // The last of the three drawer gates, and the only one that can catch a *quantity*: the kind
      // buttons and the picker between them make an empty valuable unreachable, but neither knows
      // that the seller typed 5 against a drawer holding 3.
      //
      // `validate` and not `max(path.quantity, …)`: the built-in reports `kind: 'max'`, whose message
      // can only say "en fazla 3" — and 3 what is the whole question, since adet, gram and lira all
      // reach this one field. The error carries the drawer figure already formatted in its own unit,
      // and `ValidationMessage` interpolates it (the error object is the parameter bag).
      validate(path.quantity, ({ value }) => {
        const wanted = value();
        if (wanted === null) return undefined;

        const onHand = this.available();

        return wanted > onHand
          ? { kind: 'exceedsVaultStock', available: this.namer.quantity(this.asset(), onHand) }
          : undefined;
      });
    },
    {
      // No API call here — this only appends to the in-memory basket (`SaleDraft`) — but the action
      // still has to live here rather than in a hand-rolled `(submit)` on the `<form>`: `FormRoot`
      // only runs the framework's `submit()` — which marks the whole tree touched before checking
      // validity — when a submission action is configured. Without one it silently no-ops, and a
      // separate `(submit)` handler fires anyway without ever touching the fields, so an empty
      // required box never turns red.
      submission: { action: async () => this.addLine() },
    },
  );

  /**
   * The money the line itself is in, for a cash line — the banknote the customer is being handed,
   * which is not necessarily the one the fiş is written in.
   *
   * Named once and read three times: the quote asks the server to price this against the document's
   * currency, the quantity box formats in it, and the emitted line carries it.
   */
  protected readonly assetCurrency = computed(() => this.draft().currency);

  // The shop is selling: this line is leaving the drawer.
  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.kind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Sell',
      quoteIn: this.currency,
    },
    {
      value: computed(() => this.draft().unitPrice),
      dirty: computed(() => this.itemForm.unitPrice().dirty()),
      set: (unitPrice) => this.draft.update((draft) => ({ ...draft, unitPrice })),
    },
  );

  /** What the line comes to, so the seller sees it before they commit the row. */
  protected readonly lineAmount = computed(() => {
    const { quantity, unitPrice } = this.draft();

    return lineTotalOf(quantity, unitPrice);
  });

  /**
   * Which valuable this line is for, as the drawer spells it.
   *
   * <p>Exactly one discriminator, matching the kind — the shape `ValuableRef` promises and the drawer
   * stores. A payload carrying all three is refused, and rightly: 22-karat lira is not a thing.</p>
   *
   * <p>Derived once and read by all three of the stock check, the message and the emitted line, so
   * the row that lands in the basket cannot name a different valuable from the one that was allowed
   * out of the drawer.</p>
   */
  private readonly asset = computed<ValuableRef>(() => {
    const kind = this.kind();
    const { currency, purity, goldCoinId } = this.draft();

    return {
      kind,
      currency: needsCurrency(kind) ? currency : null,
      purity: needsCurrency(kind) || needsCoin(kind) ? null : purity,
      goldCoinId: needsCoin(kind) ? goldCoinId : null,
    };
  });

  /**
   * How much of this exact valuable the drawer can still give out.
   *
   * Recomputed as the picker moves, so switching from a çeyrek the drawer is out of to one it holds
   * lifts the cap in the same breath the seller changes the select.
   */
  private readonly available = computed(() => this.stock().quantityOf(this.asset()));

  /**
   * The drawer figure printed under the quantity, in the unit this kind is counted in.
   *
   * Null while the valuable is not yet identified: a coin dialog opens with no coin picked, and
   * "Kasada: 0 adet" against no coin at all reads as a drawer that is empty.
   */
  protected readonly availableLabel = computed(() => {
    const asset = this.asset();

    if (needsCoin(asset.kind) && asset.goldCoinId === null) return null;

    return this.namer.quantity(asset, this.available());
  });

  private addLine(): undefined {
    const { quantity, unitPrice, description } = this.draft();
    if (quantity === null || unitPrice === null) return undefined;

    const asset = this.asset();

    this.added.emit({
      productId: null,
      ...asset,
      quantity,
      unitPrice,
      description: description || null,
      label: this.namer.label(asset),
    });

    this.visible.set(false);
    return undefined;
  }
}
