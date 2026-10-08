import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength, validate } from '@angular/forms/signals';
import type { DisplayCurrency, PriceBasis, SettlementUnit, ValuableKind } from '@core/api/models';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { atLeast, atMost, requiredWhen, requiredWhenTouched, SIGNAL_FORM } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import {
  defaultPurity,
  givenShelf,
  kindIcon,
  kindLabelKey,
  needsCoin,
  ValuableNamer,
  valuableRefOf,
  type ValuableEntry,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { ValuablePicker } from '@shared/valuables/valuable-picker/valuable-picker';
import { itemAsset, seededQuantity, type DraftItem, type LineLock } from '../shared/sale-draft';
import { ValuableLineFields } from '../shared/valuable-line-fields/valuable-line-fields';
import { injectValuableQuote } from '../shared/valuable-quote';

/**
 * One unbarcoded line of what the till is handing out — a coin out of the drawer, a gram of
 * bullion, or notes given as change — asked in full: which one, how much, and at what price.
 *
 * <p><b>Not how a line is added any more.</b> A line goes in from the tray under the kind buttons,
 * at the board's price, with no dialog. This is where the price is argued: a row in the basket
 * reopens here to be negotiated, and a tile nothing quotes arrives here through {@link start} so the
 * seller can type the price the board could not give.</p>
 *
 * <p>Barcoded stock does not come through here: it is scanned straight into the basket on the POS
 * screen, which is how a jeweler actually works — a dialog would put two taps between the scanner
 * and the basket. It does not come back here to be corrected either; that is `ProductLineDialog`,
 * because a product has no quantity, no karat and no coin to choose.</p>
 *
 * <p>The kind arrives from the button the seller pressed, so {@link ValuablePicker} is left with the
 * one detail that kind still needs — a coin to name, a karat, or which note.</p>
 *
 * <p>Pricing and the par-money rule are not here: they are the same on both sides of the counter
 * and live in {@link injectValuableQuote}. What is here is what a <i>sale</i> line is.</p>
 */
@Component({
  selector: 'app-item-dialog',
  imports: [AppDialog, ValuableLineFields, ValuablePicker, SIGNAL_FORM],
  templateUrl: './item-dialog.html',
})
export class ItemDialog {
  private readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();

  /** What is being handed out, decided by the button rather than asked again inside the dialog. */
  readonly kind = input.required<ValuableKind>();
  readonly currency = input.required<DisplayCurrency>();

  /** What the picker offers: the shelf a fiş hands this kind over from — gold as gram altın alone. */
  protected readonly shelf = computed(() => givenShelf(this.kind()));

  /**
   * The row being corrected, or null while a new one is being built.
   *
   * <p>Part of the re-seeding source as well as its input, so opening the dialog on a second row
   * while it is already up refills every field rather than leaving the first row's numbers
   * behind.</p>
   */
  readonly editing = input<DraftItem | null>(null);

  /**
   * The valuable a new line opens on, and how much of it — a tile the seller tapped while nothing
   * quoted it.
   *
   * <p>The tray adds a line at once when the board has its price. When it has none — the feed is down,
   * or nothing quotes that coin — the line cannot be added at zero, so it arrives here already naming
   * the çeyrek and the count, and the seller types only the price.</p>
   */
  readonly start = input<ValuableEntry | null>(null);

  /**
   * What to put in the quantity box when a *new* money line opens — the amount still outstanding.
   *
   * <p>The commonest line at a counter is the one that closes the fiş: the goods are agreed, the
   * customer is owed change, and the figure to type is the one already on the screen in front of
   * the seller. Typing it again by hand is a transcription error waiting for a busy afternoon.</p>
   *
   * <p>Only money, and only money in the document's own currency — see {@link seededQuantity}.</p>
   */
  readonly suggestedQuantity = input<number | null>(null);

  /**
   * What the drawer can still hand out. Drives three things: which coins and karats the picker greys
   * out, the "kasada" line under the quantity, and the cap on the quantity itself.
   *
   * <p>Required here — unlike on {@link ValuablePicker}, where it is optional — because a sale line
   * always comes out of a drawer. There is no shape of this dialog that should be unbounded, which is
   * exactly what separates it from the tender dialog next door.</p>
   *
   * <p>While a row is being edited the caller leaves that row out of the subtraction. Counted in, the
   * line is measured against itself: three çeyrek in the basket leave nothing on hand, and the cap
   * refuses to let the seller correct them down to two.</p>
   */
  readonly stock = input.required<ValuableStock>();

  /**
   * The basket's rate lock as this dialog is shown it — `SaleDraft.lineLock`: the lock its quote is
   * asked on and waits for, whether one is on its way, and whether the rate has to be renewed
   * first, which the price line then says in place of asking for a price typed by hand.
   *
   * <p><b>One object of signals, not three values.</b> The quote asks for a lock from an effect
   * ({@link lockNeeded}), and the basket's answer has to be true for the pass that draws next.
   * Three values handed down were a pass behind: for that pass there was a price wanted and no
   * lock coming, which is exactly how a lock that would not open reads, so the failure's notice
   * was drawn and withdrawn — and it fades as it leaves — each time a line was turned to dollars.
   * Read through this, the answer is seen the moment the basket gives it.</p>
   */
  readonly lock = input.required<LineLock>();

  /** The finished line — appended, or written back over the original, as the caller decides. */
  readonly saved = output<DraftItem>();

  /**
   * The quote wants a price and has been shown no lock to ask it on: the line opened on the fiş's
   * own money, which takes none, and the seller has turned it to something that has a rate — or
   * the lock it asked for would not open, and the seller has pressed the retry. The till takes the
   * lock — see `ValuableQuoteParams.lockNeeded`.
   */
  readonly lockNeeded = output<void>();

  /** The server no longer knows the lock the quote was asked on. */
  readonly lockRefused = output<string>();

  /** The header wears the icon and the wording of the button that opened it. */
  protected readonly icon = kindIcon;
  protected readonly labelKey = kindLabelKey;

  /** Drives the dialog's own wording: a row being corrected is not a row being added. */
  protected readonly isEditing = computed(() => this.editing() !== null);

  private readonly draft = linkedSignal({
    // Re-seeded on all three, not only on open: pressing a different kind while the dialog is up has
    // to reset the karat and the price, or a scrap line silently becomes a coin line at scrap's
    // price — and moving to another row has to bring that row's own numbers with it.
    source: () => ({
      visible: this.visible(),
      kind: this.kind(),
      editing: this.editing(),
      start: this.start(),
    }),
    computation: ({ editing, start }) => {
      if (editing !== null) {
        return {
          currency: editing.currency ?? ('TRY' as SettlementUnit),
          purity: editing.purity ?? defaultPurity(this.kind()),
          goldCoinId: editing.goldCoinId,
          quantity: editing.quantity as number | null,
          basis: editing.basis,
          price: editing.price as number | null,
          description: editing.description ?? '',
        };
      }

      // The fiş's own money, not a hard-coded lira. A shop whose documents are in USD opened every
      // new money line in TRY, so it was never "priced at par" with the document — the outstanding
      // amount was never offered, the residual never pre-filled, and the seller retyped a figure
      // already on the screen. `DisplayCurrency` is a subset of `SettlementUnit`, so the document's
      // answer is always a valid one here.
      const currency: SettlementUnit = start?.ref.currency ?? this.currency();

      return {
        currency,
        purity: start?.ref.purity ?? defaultPurity(this.kind()),
        goldCoinId: start?.ref.goldCoinId ?? null,
        quantity:
          start?.quantity ??
          seededQuantity(this.kind(), currency, this.currency(), this.suggestedQuantity),
        basis: 'PerUnit' as PriceBasis,
        price: null as number | null,
        description: '',
      };
    },
  });

  protected readonly itemForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.quantity);
      requiredWhenTouched(path.price);

      // `atLeast` and `atMost`, not `min` and `max`: those also hand the bound to the box, which
      // turns a figure typed outside it into the bound as focus leaves — a quantity of 0 became
      // 0,01, a price with a digit too many became the ceiling, and the line was saved. A figure
      // outside its bounds is refused, and stays in the box as it was typed.
      atLeast(path.quantity, 0.01);
      atLeast(path.price, 0);
      // Mirrors the ceiling `CompleteSaleDocumentCommandValidator` now applies to every line — the
      // same figure a product's own sale price has been bounded by all along, and it bounds whichever
      // figure the basis says this is.
      atMost(path.price, MAX_MONEY_AMOUNT);
      maxLength(path.description, 500);

      // Gated on touched by `requiredWhen` — see its docblock; PrimeNG paints p-invalid from
      // invalid(), so a bare conditional validate reddens the select the moment the dialog opens.
      requiredWhen(path.goldCoinId, () => needsCoin(this.kind()), 'coinRequired');

      // The last of the three drawer gates, and the only one that can catch a *quantity*: the kind
      // buttons and the picker between them make an empty valuable unreachable, but neither knows
      // that the seller typed 5 against a drawer holding 3.
      //
      // `validate` and not `atMost(path.quantity, …)`: that reports `kind: 'max'`, whose message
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
      // No API call here — this only writes to the in-memory basket (`SaleDraft`) — but the action
      // still has to live here rather than in a hand-rolled `(submit)` on the `<form>`: `FormRoot`
      // only runs the framework's `submit()` — which marks the whole tree touched before checking
      // validity — when a submission action is configured. Without one it silently no-ops, and a
      // separate `(submit)` handler fires anyway without ever touching the fields, so an empty
      // required box never turns red.
      submission: { action: async () => this.saveLine() },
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
      rateLockId: computed(() => this.lock().id()),
      lockOpening: computed(() => this.lock().opening()),
      lockExpired: computed(() => this.lock().expired()),
      lockNeeded: () => this.lockNeeded.emit(),
      lockRefused: (rateLockId) => this.lockRefused.emit(rateLockId),
    },
    {
      value: computed(() => this.draft().price),
      /**
       * A line already in the basket counts as negotiated, and so does a lot price.
       *
       * <p>The quote fills the price while this reads false, and re-seeding leaves the field clean —
       * so without the second clause a seller who opened a row to fix its quantity would watch the
       * price they agreed an hour ago be replaced by the current rate, silently, on a fiş they are
       * about to close. A number that is in the basket got there from a human.</p>
       *
       * <p>A lot price is never the feed's to fill either. The quote answers "what is one of these
       * worth", which is a rate; writing it into a box the seller has switched to mean the whole
       * line would replace 10.000 with 3.846,15 and call it a market price.</p>
       */
      dirty: computed(
        () => this.itemForm.price().dirty() || this.isEditing() || this.draft().basis === 'Lot',
      ),
      set: (price) => this.draft.update((draft) => ({ ...draft, price })),
    },
  );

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
  private readonly asset = computed<ValuableRef>(() => valuableRefOf(this.kind(), this.draft()));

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

  private saveLine(): undefined {
    const { quantity, basis, price, description } = this.draft();
    if (quantity === null || price === null) return undefined;

    const asset = this.asset();
    const editing = this.editing();

    this.saved.emit({
      productId: null,
      ...asset,
      quantity,
      basis,
      price,
      description: description || null,
      // The shop's own price for one unit on the basket's lock — what a rate renewal later measures
      // this line against. Which figure that is belongs to the quote: `ValuableQuote.labelOnSave`.
      labelPrice: this.quote.labelOnSave(
        editing && { valuable: itemAsset(editing), labelPrice: editing.labelPrice },
      ),
      // A valuable says what kind of fiş it belongs on through its own kind.
      productKind: null,
      label: this.namer.label(asset),
    });

    this.visible.set(false);
    return undefined;
  }
}
