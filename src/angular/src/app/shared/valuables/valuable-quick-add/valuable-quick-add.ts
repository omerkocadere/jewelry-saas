import {
  afterNextRender,
  Component,
  computed,
  DOCUMENT,
  inject,
  Injector,
  input,
  linkedSignal,
  LOCALE_ID,
  output,
  untracked,
} from '@angular/core';
import { outputFromObservable, toObservable } from '@angular/core/rxjs-interop';
import { form, submit, validate } from '@angular/forms/signals';
import type { DisplayCurrency } from '@core/api/models';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { injectT } from '@core/i18n';
import { atLeast, atMost, SIGNAL_FORM } from '@shared/forms';
import { roundAwayFromZero } from '@shared/money';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import {
  injectQuantityInput,
  isCountedInPieces,
  isPricedAtPar,
  isSameValuable,
  kindOfShelf,
  NO_STOCK,
  ValuableNamer,
  type ValuableEntry,
  type ValuablePrices,
  type ValuableRef,
  type ValuableShelf,
  type ValuableStock,
} from '../valuable';
import { ValuablePalette } from '../valuable-palette/valuable-palette';

/**
 * The palette plus the one question a tap sometimes still needs: how much.
 *
 * <p><b>A coin is counted by tapping.</b> Each tap is one more çeyrek, reported at once — no box, no
 * confirm, the tile's badge is the running count. Two çeyrek and a yarım are three taps.</p>
 *
 * <p><b>A weight or an amount is typed.</b> Tapping "22K" opens a box under the tray, focused so the
 * phone's number pad is already up; Enter sets the line. The box opens on what the line already holds,
 * so the tile is also how a line is corrected — and, for money at par, on that plus what is still owed,
 * because the commonest money line closes the fiş with the figure already on screen.</p>
 *
 * <p><b>The cap is the line's own quantity plus what is left.</b> {@link stock} is what can still be
 * given once the list is counted, so a line of 5 g against 20 g left may be set to 25 g — measuring it
 * against the 20 alone would refuse a correction the drawer can cover. "The line" is the one a typed
 * amount replaces ({@link replaces}), never every row of the valuable.</p>
 *
 * <p><b>A typed amount is not an entry until it is added.</b> {@link holdingChange} says so, and the
 * screen refuses to send or seal while it does — a figure left in the box used to vanish on "kaydet"
 * with a success toast over the half that was sent.</p>
 *
 * <p>No `&lt;form&gt;` element: this lives inside the drawer dialogs' own forms, and a nested form is
 * invalid HTML whose Enter would submit the outer one. The field is still Signal Forms, confirmed
 * through `submit()`, so a refused amount says why under the box.</p>
 */
@Component({
  selector: 'app-valuable-quick-add',
  imports: [ButtonDirective, FloatLabel, InputNumber, ValuablePalette, SIGNAL_FORM],
  templateUrl: './valuable-quick-add.html',
  host: { class: 'flex flex-col gap-3' },
})
export class ValuableQuickAdd {
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly namer = inject(ValuableNamer);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** The shelf whose tray is open — see {@link ValuablePalette.shelf}. */
  readonly shelf = input.required<ValuableShelf>();
  /** What can still be given, on a screen that is spending — see {@link ValuablePalette.stock}. */
  readonly stock = input<ValuableStock | null>(null);
  readonly added = input<ValuableStock>(NO_STOCK);

  /**
   * What the line a typed amount replaces holds, where that is not the whole of {@link added}: the POS
   * basket may hold a valuable on a lot row and a plain row, and a typed weight lands on the plain one
   * only. Null on a list of one line per valuable.
   */
  readonly replaces = input<ValuableStock | null>(null);

  readonly prices = input<ValuablePrices | null>(null);
  readonly currency = input<DisplayCurrency>('TRY');

  /**
   * What is still owed on this side of the counter — added to a money-at-par line as its box opens, so
   * the box offers the figure that settles. Read once, as the box opens: a figure that followed the
   * basket afterwards would rewrite a number the seller is in the middle of typing.
   */
  readonly suggestedAmount = input<number | null>(null);

  /**
   * A line asked to be corrected: the box opens on it, on what the line holds, as soon as this tray
   * is built. The entry builds a fresh tray for every such ask, so a figure half-typed in an earlier
   * box can never be what the pencil shows.
   */
  readonly target = input<ValuableRef | null>(null);

  /** Distinguishes this box's input when a screen shows two quick-adds — the two POS baskets. */
  readonly idPrefix = input('quickAdd');

  readonly entered = output<ValuableEntry>();

  /** What the line a typed amount replaces holds — the box's seed and the base of its cap. */
  protected readonly line = computed(() => this.replaces() ?? this.added());

  /**
   * The weighed or money valuable whose box is open: the line asked to be corrected ({@link target})
   * if there is one, otherwise none — and the same again whenever the tray changes shelf or is asked
   * for another line. Taps on the tiles set it from there.
   */
  protected readonly open = linkedSignal<
    { readonly shelf: ValuableShelf; readonly target: ValuableRef | null },
    ValuableRef | null
  >({
    source: () => ({ shelf: this.shelf(), target: this.target() }),
    computation: ({ target }) => target,
  });

  private readonly entry = linkedSignal({
    source: this.open,
    computation: (ref) => ({ amount: ref === null ? null : untracked(() => this.seed(ref)) }),
  });

  /** The most the open line may be set to, or null where nothing bounds it. */
  private readonly cap = computed(() => {
    const ref = this.open();
    const stock = this.stock();

    if (ref === null || stock === null) return null;

    return roundAwayFromZero(stock.quantityOf(ref) + this.line().quantityOf(ref), 2);
  });

  // No `required`: an empty box is nothing to add, not a mistake — "Ekle" simply waits for a figure.
  // Required, it said "22K Gram Altın alanı zorunludur" the instant the seller left an empty 22K box
  // for 24K, since leaving is a blur and a blur is a touch.
  protected readonly amountForm = form(this.entry, (path) => {
    // `atLeast` and `atMost`, not `min` and `max`: those also hand the bound to the box, which
    // turns a figure typed outside it into the bound as focus leaves and on Enter — a typed 0 went
    // onto the fiş as a line of 0,01, and an amount with a digit too many as the ceiling. An
    // amount outside its bounds is refused, and stays in the box as it was typed.
    atLeast(path.amount, 0.01);
    // A money line's quantity is its amount, and the server bounds every one.
    atMost(path.amount, MAX_MONEY_AMOUNT);

    // `validate` and not `atMost`: the message has to say "20,00 gr", and only the valuable knows
    // its unit. The error object is the message's parameter bag — the sell dialog's own key.
    validate(path.amount, ({ value }) => {
      const wanted = value();
      const ref = this.open();
      const cap = this.cap();

      if (wanted === null || ref === null || cap === null || wanted <= cap) return undefined;

      return { kind: 'exceedsVaultStock', available: this.namer.quantity(ref, cap) };
    });
  });

  protected readonly quantityInput = injectQuantityInput(
    () => this.open()?.kind ?? kindOfShelf(this.shelf()),
    () => this.open()?.currency ?? null,
  );

  protected readonly amountId = computed(() => `${this.idPrefix()}Amount`);

  protected readonly openLabel = computed(() => {
    const ref = this.open();

    return ref === null ? '' : this.namer.label(ref);
  });

  protected readonly capLabel = computed(() => {
    const ref = this.open();
    const cap = this.cap();

    return ref === null || cap === null
      ? null
      : this.t('valuable.palette.onHand', { quantity: this.namer.quantity(ref, cap) });
  });

  /** "Güncelle" over a line that exists, "Ekle" over one that does not. */
  protected readonly isUpdate = computed(() => {
    const ref = this.open();

    return ref !== null && this.line().quantityOf(ref) > 0;
  });

  /** The box holds a figure — what "Ekle" waits for. */
  protected readonly filled = computed(() => this.entry().amount !== null);

  /** An amount sits in the box and has not been added. */
  private readonly holding = computed(() => this.open() !== null && this.filled());

  /**
   * Whether an amount is typed but not yet added — false again once it is added, closed, or the tray
   * moves on. An output rather than a read of this component, for `PureGoldRate`'s reason: the screen
   * gates its own submit on it.
   */
  readonly holdingChange = outputFromObservable(toObservable(this.holding));

  constructor() {
    // A tray built for a line to correct has its box open from the first frame; the focus goes where
    // the tile taps put it. A DOM call, so after render, once the inputs are in.
    afterNextRender(() => {
      if (this.target() !== null) this.focusAmountBox();
    });
  }

  protected pick(ref: ValuableRef): void {
    if (isCountedInPieces(ref.kind)) {
      this.emit({ ref, quantity: 1, replace: false });
      return;
    }

    // The open tile tapped again leaves the box as it is — resetting it would empty a box whose
    // `open` does not change, and nothing would seed it again.
    const open = this.open();
    if (open !== null && isSameValuable(open, ref)) return;

    this.amountForm.amount().reset(null);
    this.open.set(ref);

    afterNextRender(() => this.focusAmountBox(), { injector: this.injector });
  }

  /**
   * Focused so the number pad is up the moment the box is, with what it opened on selected: the first
   * key replaces the figure, and Backspace clears it. Left to the browser, the caret sat after the
   * " gr" suffix, where Backspace tries the suffix and does nothing. Scrolled only as far as it
   * takes, so a tray already in view does not jump.
   */
  private focusAmountBox(): void {
    const box = this.document.getElementById(this.amountId());

    box?.focus();
    if (box instanceof HTMLInputElement) box.select();
    box?.scrollIntoView?.({ block: 'nearest' });
  }

  protected async confirm(): Promise<void> {
    await submit(this.amountForm, async () => {
      const ref = this.open();
      const amount = this.entry().amount;

      if (ref === null || amount === null) return undefined;

      this.emit({ ref, quantity: amount, replace: true });
      this.close();
      return undefined;
    });
  }

  protected close(): void {
    this.amountForm.amount().reset(null);
    this.open.set(null);
  }

  /**
   * What the box opens on: the line's own quantity, plus — for money at par — what is still owed, so
   * the figure on offer is the one that closes the fiş whether or not the line exists yet. Nothing
   * when both are nothing.
   */
  private seed(ref: ValuableRef): number | null {
    const onList = this.line().quantityOf(ref);
    const suggested = this.suggestedAmount() ?? 0;
    const owed =
      isPricedAtPar(ref.kind, ref.currency, this.currency()) && suggested > 0 ? suggested : 0;
    const seed = roundAwayFromZero(onList + owed, 2);

    return seed > 0 ? seed : null;
  }

  private emit(entry: ValuableEntry): void {
    this.entered.emit(entry);

    // A short tick where the phone has one — the thumb is on the glass, the eyes are on the customer.
    this.document.defaultView?.navigator?.vibrate?.(8);
  }
}
