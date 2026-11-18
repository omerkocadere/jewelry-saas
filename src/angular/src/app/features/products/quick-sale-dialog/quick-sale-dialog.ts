import {
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
  signal,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { lastValueFrom } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { form, readonly, type FieldTree, type TreeValidationResult } from '@angular/forms/signals';
import type {
  CompleteSaleDocumentCommand,
  CounterpartyOptionDto,
  VaultSummaryDto,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { MAX_MONEY_AMOUNT } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { isApprovalRequired } from '@shared/compliance/approval';
import { IdentificationFlow } from '@shared/compliance/identification-flow';
import { IdentificationPrompt } from '@shared/compliance/identification-prompt/identification-prompt';
import { CounterpartyPicker } from '@shared/counterparties/counterparty-picker/counterparty-picker';
import { SIGNAL_FORM, atLeast, atMost, requiredWhenTouched, submitToApi } from '@shared/forms';
import { formatMoney } from '@shared/money';
import { BelowCostDialog, belowCostLosses, type BelowCostLine } from '@shared/pricing';
import { holdsSuggestion, lossAnswer, reaskOutcome } from './live-price';
import { RateLockHolder, recordLapse } from '@shared/pricing/rate-lock';
import { AppDialog } from '@shared/ui';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputGroup } from 'primeng/inputgroup';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';

/**
 * The agreed price. Named rather than inferred because {@link QuickSaleDialog.send} takes the field
 * tree as a parameter, and a `typeof this.saleForm` there refers to its own initializer.
 */
interface AgreedSale {
  salePrice: number | null;
}

/** What an async path started under: see `QuickSaleDialog.isOver`. */
interface Opening {
  readonly opening: object;
  readonly productId: number;
}

/** A loss the server reported, and the lock the refused fiş carried — the one it was worked out on. */
interface LossQuestion {
  readonly lines: BelowCostLine[];
  readonly askedOn: string;
}

/**
 * Sells one piece for cash without leaving the product screen — a real fiş, the same
 * `CompleteSaleDocumentCommand` the till sends, with one product line and one cash tender.
 *
 * <p><b>Cash in the tenant's own money, and nothing else.</b> A card needs a terminal and its
 * commission, a havale its account, a trade-in or a debt a basket — that is the till's job, and the
 * dialog hands the piece there instead of growing into a second one (see {@link sellAtTill}).</p>
 *
 * <p><b>The drawer defaults, it is not guessed.</b> Only drawers in the piece's own store are
 * offered, because the server refuses the rest. Among them the till's own rule picks
 * (`defaultDrawerId`): the store's kasa, else the only drawer, else the one this counter last sold
 * from. With one drawer there is nothing to ask, so no select is shown; with several and no answer
 * the seller picks.</p>
 */
@Component({
  selector: 'app-quick-sale-dialog',
  templateUrl: './quick-sale-dialog.html',
  imports: [
    AppDialog,
    BelowCostDialog,
    ButtonDirective,
    CounterpartyPicker,
    FloatLabel,
    FormsModule,
    IdentificationPrompt,
    InputGroup,
    InputNumber,
    Message,
    Select,
    SIGNAL_FORM,
  ],
})
export class QuickSaleDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model<boolean>(false);
  readonly productId = input.required<number>();
  readonly storeId = input.required<number>();
  /** Whether the piece has a list price at all — an unfinished card has nothing to fill in. */
  readonly priced = input<boolean>(false);
  /** How the piece is named on the loss card — the screen's own label, as at the counter. */
  readonly productLabel = input<string>('');
  readonly saved = output<void>();
  /**
   * Anything this dialog does not take — a card, a havale, a trade-in, a debt. The parent navigates,
   * because it knows whether it is a page or a drawer.
   */
  readonly sellAtTill = output<void>();

  private readonly sales = inject(SalesService);
  private readonly products = inject(ProductsService);
  private readonly valuations = inject(ValuationsService);
  private readonly vaultsApi = inject(VaultsService);
  private readonly rememberedDrawer = inject(RememberedDrawer);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  /**
   * The rate snapshot the price in the box was read on, and the one the fiş is sealed on.
   *
   * <p>The dialog's own, for the till's reason: "anlık fiyat" used to be worked out at the rate of
   * the tap and the fiş sealed at the rate of the press, seconds of market apart. One lock for both,
   * and the piece is sold at the rate its price was told at.</p>
   *
   * <p>One opening of the dialog, one lock — released as it closes, and ended with the screen; see
   * the constructor.</p>
   */
  private readonly rateLock = new RateLockHolder(() =>
    lastValueFrom(this.valuations.openRateLock()),
  );

  constructor() {
    // A price read for the last customer must not be what the next one is sealed on. `untracked`
    // because releasing writes the holder's own signals.
    effect(() => {
      if (!this.visible()) {
        untracked(() => {
          this.rateLock.release();
          this.identification.reset();
        });
      }
    });

    // "Not linked" answered a question about the sum that was asked about. Another price is another sum.
    effect(() => {
      this.noticedFigure();
      untracked(() => this.identification.forgetAnswer());
    });

    // A screen that is left takes the holder along, for good — ended, where a close releases it.
    // A release lets the next opening take a lock, which is why one that lands late is answered
    // with another: here there is no next opening, and that was a lock opened by a screen that had
    // gone. The timer counting a held lock down goes with it too.
    inject(DestroyRef).onDestroy(() => this.rateLock.end());
  }

  /** The document's money. Product prices already arrive in it, so there is nothing to convert. */
  protected readonly currency = inject(LookupData).preferredCurrency;

  // ── Drawer ───────────────────────────────────────────────────────────
  /**
   * Fetched as the dialog is created, not as it opens. The parent mounts this only beside a sell
   * button that can be pressed, so the list is in by the press: a second drawer's picker is part of
   * the dialog's first frame. Gated on `visible`, the picker arrived a few hundred ms after the
   * dialog, pushed the whole box up and left "Nakit Sat" grey until the list was in — on a phone's
   * connection a visible jump on every sale.
   *
   * Not suppressed: the dialog has no inline error panel for it, so the toast is its report and the
   * sell button simply stays disabled.
   */
  private readonly vaultsResource = rxResource({
    params: () => ({}),
    stream: () => this.vaultsApi.getMyVaults(),
  });

  private readonly vaults = valueOr<VaultSummaryDto[], VaultSummaryDto[]>(this.vaultsResource, []);

  /** Drawers the server will let this piece be sold through: this user's, in the piece's store. */
  private readonly storeDrawers = computed(() =>
    this.vaults().filter((v) => v.storeId === this.storeId()),
  );

  /** {@link storeDrawers} as the select's options. */
  protected readonly drawers = computed(() =>
    this.storeDrawers().map((v) => ({ id: v.id, label: v.name })),
  );

  /** Loaded, and nothing to sell through — said in words, with the till as the way on. */
  protected readonly noDrawer = computed(
    () => this.vaultsResource.hasValue() && this.drawers().length === 0,
  );

  /**
   * Where the till would start for this store — see `defaultDrawerId`: the store's kasa, the only
   * drawer, or the one this counter last sold from; otherwise none, and the seller picks. The same
   * start the till and the collection dialog make, so a seller moving between them finds the same
   * drawer already chosen. A hand pick holds while the list still has it, as the till's does
   * (`SaleDraft.vaultId`): picking also remembers the drawer, and a computation that tracked the
   * memory would start over on that very write — back on the kasa, with the select still showing
   * the pick and the sale rung up in the kasa.
   */
  protected readonly vaultId = linkedSignal<VaultSummaryDto[], number | null>({
    source: this.storeDrawers,
    computation: (list, previous) =>
      previous?.value != null && list.some((drawer) => drawer.id === previous.value)
        ? previous.value
        : defaultDrawerId(list, untracked(this.rememberedDrawer.id)),
  });

  /** A drawer picked by hand is also this counter's drawer next time — the till remembers it too. */
  protected chooseDrawer(vaultId: number | null): void {
    this.vaultId.set(vaultId);
    this.rememberedDrawer.remember(vaultId);
  }

  // ── Customer ─────────────────────────────────────────────────────────
  /** Optional: a paid-up fiş needs no name, but one given puts the sale in that customer's history. */
  protected readonly customer = linkedSignal<boolean, CounterpartyOptionDto | null>({
    source: this.visible,
    computation: () => null,
  });

  /**
   * The owner has to approve this customer before a fiş can be written (a screening held them). Said where the seller
   * is looking, for that customer alone — another one, or a closed dialog, is not held.
   */
  protected readonly approvalHeld = linkedSignal<CounterpartyOptionDto | null, boolean>({
    source: this.customer,
    computation: () => false,
  });

  /**
   * The customer's identity, or the question whether earlier transactions are linked, when the fiş reaches the
   * threshold (Tedbirler Yön. md. 5). Only the server can say so: it adds the customer's earlier transactions up.
   * Each answer sends the same fiş again with what was taken, and the server judges it again.
   */
  protected readonly identification = new IdentificationFlow();

  /** The counter answered the identification: the same fiş goes again. */
  protected resend(): void {
    void this.send(this.saleForm);
  }

  // ── Price ────────────────────────────────────────────────────────────
  /**
   * Re-seeded empty each time the dialog opens. The list price is a suggestion, and
   * {@link fillLivePrice} is how the seller accepts it.
   */
  private readonly sale = linkedSignal<boolean, AgreedSale>({
    source: this.visible,
    computation: () => ({ salePrice: null }),
  });

  protected readonly saleForm = form(
    this.sale,
    (path) => {
      // The floor is 0.01 because the input carries `maxFractionDigits=2`; the ceiling mirrors the
      // sale validator's `MaxTypedAmount`.
      //
      // `atLeast` and `atMost`, not `min` and `max`: those also hand the bound to the box, which
      // turns a figure typed outside it into the bound as focus leaves — a typed 0 was sold at
      // ₺0,01, and a price with a digit too many at the ceiling, by the same tap. A price outside
      // its bounds is refused, and stays in the box as it was typed.
      requiredWhenTouched(path.salePrice);
      atLeast(path.salePrice, 0.01);
      atMost(path.salePrice, MAX_MONEY_AMOUNT);

      // Not while a fiş is on its way or "anlık fiyat" is being read — see `inFlight`. The fiş
      // carries the figure the box held as the button was pressed, so one typed meanwhile would sit
      // on screen beside a sale made at another; and the live price, when it lands, is written over
      // whatever is there.
      //
      // Read-only, never disabled: disabling a focused input blurs it, and on a phone the keyboard
      // goes with the focus — on every "anlık" tap. The till's scan box made the same choice for the
      // same reason (`PosScreen.submitTypedCode`). PrimeNG's InputNumber takes the field's state
      // through its own `readonly` input and keeps the caret where it was.
      readonly(path.salePrice, { when: () => this.inFlight() });
    },
    {
      submission: {
        action: (field) => this.send(field),
      },
    },
  );

  /**
   * True while the live price is being fetched — the button spins and cannot be pressed twice. What
   * else waits for it is {@link inFlight}'s to say.
   *
   * <p><b>One opening's, like everything else here.</b> A tap still out when the dialog closes
   * belongs to an opening that is over: the next one starts with nothing in flight, and the old
   * tap, when it settles, leaves this alone — see {@link fillLivePrice}.</p>
   */
  protected readonly fetchingPrice = linkedSignal<boolean, boolean>({
    source: this.visible,
    computation: () => false,
  });

  /**
   * The live price the box was last filled with, or null while the seller typed the figure
   * themselves. What tells a price the lock stands behind from one somebody agreed: only the first
   * is read again when the lock runs out.
   */
  private readonly livePrice = linkedSignal<boolean, number | null>({
    source: this.visible,
    computation: () => null,
  });

  /**
   * What a price notice is said about: one opening of the dialog, and the figure in its box.
   * Compared by value, so only an opening that ends or a box that holds another figure is a change.
   */
  private readonly noticedFigure = computed(
    () => ({ open: this.visible(), box: this.sale().salePrice }),
    { equal: (a, b) => a.open === b.open && a.box === b.box },
  );

  /**
   * What the seller must be told about the live price before pressing again, until they act on it:
   * the lock behind it ran out and the piece costs `amount` on the new one, or nothing quotes the
   * piece any more (`amount` null). Null while there is nothing to say.
   *
   * <p><b>Gone once the box holds another figure.</b> The notice is about what the dialog put, or
   * could not put, in the box. Written after the box wherever both are, and dropped the moment the
   * seller types over it: "anlık fiyat artık ₺21.240,02" under a box that reads ₺21.000 is about a
   * figure that is no longer there.</p>
   */
  private readonly priceNotice = linkedSignal<
    { open: boolean; box: number | null },
    { amount: number | null } | null
  >({
    source: this.noticedFigure,
    computation: () => null,
  });

  /** {@link priceNotice} in words — the one line under the field. */
  protected readonly priceNoticeText = computed(() => {
    const notice = this.priceNotice();
    if (notice === null) return null;

    return notice.amount === null
      ? this.t('productDetail.quickSale.priceUnavailable')
      : this.t('productDetail.quickSale.priceRenewed', {
          amount: formatMoney(notice.amount, this.locale, this.currency()),
        });
  });

  /**
   * Fills in the list price as the server prices it right now.
   *
   * <p><b>Fetched on the tap, not taken from the page.</b> The price the product screen loaded with
   * was worked out from the rate at that moment, and a screen left open at the counter goes on showing
   * it while gold moves. A button called "anlık" has to mean now: every tap opens a new rate lock and
   * the price is read on it — and the fiş is then sealed on that same lock, so the piece sells at the
   * rate this figure was worked out from.</p>
   *
   * <p><b>No price is said, never filled in.</b> When the lock holds no rate the piece needs, the
   * server answers no price at all. The seller is told, rather than offered a live price of
   * nothing; a box that still held the previous suggestion is emptied, one the seller typed is
   * left alone.</p>
   *
   * <p>An answer for an opening that is over is dropped — see {@link isOver}.</p>
   *
   * <p>Not suppressed: the dialog has no inline state for a failed read, so the interceptor's toast is
   * the report and the box keeps whatever it held.</p>
   */
  protected async fillLivePrice(): Promise<void> {
    const stamp = this.stamp();
    this.fetchingPrice.set(true);
    this.priceNotice.set(null);

    try {
      const rateLockId = await this.rateLock.renew();
      if (this.isOver(stamp)) return;

      const price = await this.readLivePrice(stamp, rateLockId);
      if (this.isOver(stamp)) return;

      const suggested = this.livePrice();
      this.livePrice.set(price);

      if (price !== null) {
        this.sale.set({ salePrice: price });
      } else {
        // Nothing quotes the piece. The old suggestion is stale and must not be sellable by a tap;
        // a figure the seller typed is left alone.
        if (holdsSuggestion(this.sale().salePrice, suggested)) this.sale.set({ salePrice: null });
        this.priceNotice.set({ amount: null });
      }
    } catch {
      // Reported by the interceptor; nothing to undo here.
    } finally {
      // This opening's tap alone. One that settles after its opening is over must not stop the
      // spinner of a tap the opening after it has in flight.
      if (this.opening() === stamp.opening) this.fetchingPrice.set(false);
    }
  }

  /** The piece's live price on a lock, or null when nothing quotes it there. */
  private async readLivePrice(stamp: Opening, rateLockId: string): Promise<number | null> {
    const product = await lastValueFrom(
      this.products.getProductById(stamp.productId, { rateLockId }),
    );

    return product.price ?? null;
  }

  /**
   * One token per opening of the dialog: new every time it opens or closes, so an answer that was
   * asked for in one opening can tell it is being delivered to another.
   */
  private readonly opening = linkedSignal<boolean, object>({
    source: this.visible,
    computation: () => ({}),
  });

  /** The opening and the piece an async path starts under — taken before its first `await`. */
  private stamp(): Opening {
    return { opening: this.opening(), productId: this.productId() };
  }

  /**
   * Whether the opening and the piece a path started under are gone — the dialog closed, or went to
   * another product, while it was awaiting. Such an answer is dead: nothing is written for it and no
   * fiş is sent on it.
   *
   * <p>Releases the lock as it says so. {@link RateLockHolder} hands a late open to whoever is
   * waiting, so one that lands after the dialog closed leaves a live lock behind, and the next
   * opening's hand-typed price would be sealed on it.</p>
   *
   * <p><b>Unless a later opening is on screen</b> — {@link overtaken}. The lock in hand is then that
   * opening's own, and a stale answer touches nothing of it: released, the next "Nakit Sat" took a
   * new lock and read the price all over again.</p>
   */
  private isOver(stamp: Opening): boolean {
    const over = this.opening() !== stamp.opening || this.productId() !== stamp.productId;
    if (over && !this.overtaken(stamp)) this.rateLock.release();

    return over;
  }

  /**
   * Whether the dialog has been opened again since a path started: its own opening is over and
   * another is on screen. The token alone cannot say so — it is new at the close as well, when
   * there is no opening for the lock to belong to.
   */
  private overtaken(stamp: Opening): boolean {
    return this.visible() && this.opening() !== stamp.opening;
  }

  /**
   * The lock a fiş that carries no agreed loss is sealed on — or null when the live price moved under
   * a lapsed lock, and the seller has to see the new figure before anything is sold. (One that
   * carries an agreed loss is sealed on the lock the loss was asked on: see {@link send}.)
   *
   * <p>The lock in hand while it is live. Otherwise a new one: there was none because the price was
   * typed by hand, or the one behind "anlık fiyat" has run out. In the second case the price is read
   * again on the new lock — see {@link movedOn}.</p>
   *
   * <p>All or nothing, as at the till: a price that could not be read again gives the new lock up,
   * so the next press starts over rather than selling the old figure at the new rate unasked.</p>
   *
   * <p>Null as well when the opening ended while this was awaiting — see {@link isOver}.</p>
   */
  private async lockToSealOn(stamp: Opening): Promise<string | null> {
    const live = this.rateLock.liveId();
    if (live !== null) return live;

    const rateLockId = await this.rateLock.renew();
    if (this.isOver(stamp)) return null;

    try {
      return (await this.movedOn(stamp, rateLockId)) ? null : rateLockId;
    } catch (error) {
      this.rateLock.refuse(rateLockId);
      throw error;
    }
  }

  /**
   * Reads the live price again on a new lock and, if the box held the old one and it moved, says so.
   * True when it did — nothing is sold until the seller has seen it.
   *
   * <p><b>A figure the seller typed is theirs.</b> There is no live price behind it to read again,
   * so it is never touched — the same rule the till keeps for a price somebody argued.</p>
   *
   * <p><b>Moved to nothing</b> — the new lock holds no rate for the piece — empties the box and says
   * so: the old suggestion must not be sold by a second tap. A price of zero is never written.</p>
   *
   * <p>An opening that ended while the price was being read: true, and nothing is written.</p>
   */
  private async movedOn(stamp: Opening, rateLockId: string): Promise<boolean> {
    const was = this.livePrice();
    if (!holdsSuggestion(this.sale().salePrice, was)) return false;

    const now = await this.readLivePrice(stamp, rateLockId);
    if (this.isOver(stamp)) return true;

    const outcome = reaskOutcome(was!, now);
    this.livePrice.set(now);

    switch (outcome.kind) {
      case 'same':
        return false;
      case 'moved':
        this.sale.set({ salePrice: outcome.box });
        this.priceNotice.set({ amount: outcome.box });
        return true;
      case 'unpriced':
        this.sale.set({ salePrice: null });
        this.priceNotice.set({ amount: null });
        return true;
    }
  }

  // ── Selling under cost ───────────────────────────────────────────────
  /**
   * The loss the server reported and the lock it was asked on, or null while there is nothing to
   * ask. Only an owner reaches it: the seller floor refuses staff first, with no way past.
   *
   * <p>The lock is kept with the figures because the owner's "yes" is good on that lock and no other
   * — `lossAnswer` holds the rule.</p>
   */
  private readonly lossQuestion = signal<LossQuestion | null>(null);

  /** The losing lines of the open question — what the loss card draws. */
  protected readonly belowCost = computed(() => this.lossQuestion()?.lines ?? null);

  /** True while the resend is in flight — the dialog locks all four of its exits on it. */
  private readonly resending = signal(false);

  protected onBelowCostVisible(visible: boolean): void {
    if (!visible) this.lossQuestion.set(null);
  }

  /** The owner means it: the same fiş again, with the loss agreed to — at the rate it was asked on. */
  protected acceptLoss(): void {
    void this.send(this.saleForm, true);
  }

  /**
   * One cash fiş for one piece: sent plainly, and again when the owner says yes to a loss.
   *
   * <p>The cash tender is the price itself — on a money tender the quantity is the amount and the
   * unit price is 1 — so the fiş settles in full and leaves nothing on any account.</p>
   *
   * <p><b>Sealed on the dialog's lock</b>, the one "anlık fiyat" read its price on. When that lock
   * has run out — here, or on the server while the fiş was on its way — the price is read again on a
   * new one, and if it moved nothing is sold: the box holds the new figure, the notice says so, and
   * the seller presses again.</p>
   *
   * <p><b>A loss is agreed to on the lock it was asked on, or it is asked again.</b> `lossAnswer`
   * decides which, as the button is pressed. When that lock is no longer the live one the question
   * closes and the fiş goes out plainly on a live lock, so the server asks with the loss as it is now
   * — the till's rule, "the question goes with the rate". The price is not touched either way: what
   * is sent is the figure in the box.</p>
   *
   * <p><b>Never while "anlık" is reading.</b> The figure in the box is about to be replaced and,
   * read-only, has not been validated — see {@link inFlight}.</p>
   *
   * @param accepting The press is the owner's "yes" on the loss card, not "Nakit Sat".
   */
  private async send(
    field: FieldTree<AgreedSale>,
    accepting = false,
  ): Promise<TreeValidationResult> {
    // Nothing is sent while "anlık" is reading — `inFlight`. The button is greyed for that time;
    // this is the same rule for anything that reaches here anyway, Enter in the box included. Empty
    // rather than an error, for `submitToApi`'s own reason: an error would leave the form invalid
    // and the next press dead.
    if (this.fetchingPrice()) return [];

    // Non-null: the sell button is disabled without a drawer. And the price has been validated:
    // `submit()` touches the tree and reads its validity before it calls this, and the one time the
    // box is not validated — read-only, while a read is out — has just been turned away.
    const vaultId = this.vaultId()!;
    const price = this.sale().salePrice!;
    const currency = this.currency();

    const stamp = this.stamp();

    if (accepting) this.resending.set(true);

    this.priceNotice.set(null);
    this.approvalHeld.set(false);

    // Before anything is awaited: the lock that counts is the one live as the button is pressed.
    const answer = lossAnswer(
      accepting,
      this.lossQuestion()?.askedOn ?? null,
      this.rateLock.liveId(),
    );
    if (answer.kind === 'askAgain') this.lossQuestion.set(null);

    const acceptLoss = answer.kind === 'accepted';

    let sealOn: string | null;
    try {
      sealOn = answer.kind === 'accepted' ? answer.sealOn : await this.lockToSealOn(stamp);
    } catch {
      // Reported by the interceptor. Empty rather than an error on the form, for `submitToApi`'s own
      // reason: an error would leave the form invalid and the next press of "Nakit Sat" dead.
      this.resending.set(false);
      return [];
    }

    // The live price moved under a lapsed lock (or the opening ended). The seller has been told, and
    // nothing is sold until they have seen it and pressed again.
    if (sealOn === null) {
      this.resending.set(false);
      return [];
    }

    const rateLockId = sealOn;
    const counterpartyId = this.customer()?.id ?? null;
    const identified = this.identification.extrasFor(counterpartyId);

    const command: CompleteSaleDocumentCommand = {
      vaultId,
      counterpartyId,
      currency,
      currentAccountUnit: null,
      occurredAt: null,
      notes: null,
      items: [
        {
          productId: this.productId(),
          kind: null,
          currency: null,
          purity: null,
          goldCoinId: null,
          quantity: 1,
          basis: 'PerUnit',
          price,
          description: null,
        },
      ],
      tenders: [
        {
          tenderKind: 'Cash',
          currency,
          purity: null,
          goldCoinId: null,
          quantity: price,
          basis: 'PerUnit',
          price: 1,
          card: null,
          settlementVaultId: null,
          description: null,
        },
      ],
      acceptLoss,
      // An id, never a rate: the figures are the server's own copy.
      rateLockId,
      identityVerificationId: identified.identityVerificationId,
      linkedAnswer: identified.linkedAnswer,
    };

    let asked: LossQuestion | null = null;
    let lapsed = false;
    const failure = await submitToApi(
      field,
      (o) => this.sales.completeSale(command, o),
      (error) => {
        // The server gave the lock up first: it restarted, or its ten minutes ran out before ours.
        // No fiş was written, and the interceptor has said why.
        if (recordLapse(this.rateLock, rateLockId, error)) {
          lapsed = true;
          return;
        }

        // The owner has to approve this customer first. Nothing was written; the toast says it once and this keeps
        // saying it where the seller is looking.
        if (isApprovalRequired(error)) {
          this.approvalHeld.set(true);
          return;
        }

        // The customer's identity is asked for. Nothing was written; the dialog that opens answers it, and its
        // answer sends this fiş again.
        if (this.identification.take(error)) return;

        const reported = belowCostLosses(error);
        if (reported && !acceptLoss) {
          asked = {
            lines: reported.map((loss) => ({ ...loss, label: this.productLabel() })),
            askedOn: rateLockId,
          };
        }
      },
    );

    if (lapsed) {
      // Asked again at once rather than on the next press, so the seller sees what the piece costs
      // on the new lock before deciding to press at all.
      try {
        await this.lockToSealOn(stamp);
      } catch {
        // Reported by the interceptor; the next press tries again.
      }
    }

    this.resending.set(false);
    // Nothing is written into the next opening's dialog for a fiş sent from one that is over.
    this.lossQuestion.set(this.isOver(stamp) ? null : asked);

    if (failure) return failure;

    this.toast.success(this.t('sale.completed'));
    this.visible.set(false);
    this.saved.emit();
    return undefined;
  }

  /** Locked while either send is in flight, so the owner cannot agree to the same loss twice. */
  protected readonly busy = computed(() => this.saleForm().submitting() || this.resending());

  /**
   * A read or a send is in flight. For that time the figure in the box cannot be changed and the
   * sale cannot be sent — and the box keeps its focus, and the phone its keyboard.
   *
   * <p><b>One rule, read three times</b>: by the box, which is read-only for that time
   * ({@link saleForm}); by "Nakit Sat" and "anlık", which are greyed; and by {@link send}, which
   * sends nothing while a read is out whoever asks.</p>
   *
   * <p><b>The two halves need each other.</b> A read-only field is not validated — neither is a
   * disabled one — so while the read is out an empty box is "valid" and nothing says "zorunludur".
   * Left pressable, "Nakit Sat" sent a fiş with no price on an empty box, and on a typed one sold
   * at the typed figure while the live price landed over it.</p>
   */
  protected readonly inFlight = computed(() => this.busy() || this.fetchingPrice());
}
