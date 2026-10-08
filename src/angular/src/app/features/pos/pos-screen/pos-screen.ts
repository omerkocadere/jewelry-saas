import { HttpErrorResponse } from '@angular/common/http';
import {
  afterRenderEffect,
  Component,
  computed,
  DestroyRef,
  DOCUMENT,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  linkedSignal,
  signal,
  untracked,
  viewChild,
  LOCALE_ID,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { NgTemplateOutlet } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { lastValueFrom } from 'rxjs';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { suppressErrors } from '@core/interceptors';
import { injectScanner } from '@core/scanning';
import { PRODUCT_CODE_MIN_LENGTH } from '@core/constants';
import type {
  CompleteSaleDocumentCommand,
  GetCounterRateParams,
  SettlementUnit,
  ProductDto,
  ProductState,
  SaleItemInput,
  SaleKind,
  SaleTenderInput,
  TenderKind,
  ValuableKind,
  VaultSummaryDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { EmptyState, Explain, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import {
  balanceToneClass,
  exceedsCreditLimit,
  formatFine,
  formatSettlement,
  isMetalUnit,
  SettlementPipe,
} from '@shared/money';
import {
  GIVEN_VALUABLE_KINDS,
  GoldCoinCatalog,
  kindLabelKey,
  ValuableNamer,
  type ValuableEntry,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import {
  BelowCostDialog,
  belowCostLosses,
  type BelowCostLine,
  type BelowCostLoss,
} from '@shared/pricing';
import { labelOfPiece } from '@shared/pricing/label-of-piece';
import { isRateLockExpired, recordLapse, reportingRefusal } from '@shared/pricing/rate-lock';
import { VaultContentsDrawer } from '../shared/vault-contents-drawer/vault-contents-drawer';
import { kindsInStock, vaultStock } from '../shared/vault-stock';
import { declaredRate, isRateRefusal, PureGoldRate } from './pure-gold-rate/pure-gold-rate';
import { BASKET_TONE, type Basket } from './basket-tone';
import { whenFalse } from './when-false';
import { whileOnScreen } from './while-on-screen';
import { FormsModule } from '@angular/forms';
import { SessionStore } from '@core/state/session.store';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { ItemDialog } from '../item-dialog/item-dialog';
import { ProductLineDialog } from '../product-line-dialog/product-line-dialog';
import {
  sortedByLabel,
  valuableKindButton,
  type KindButton,
} from '@shared/valuables/kind-buttons/kind-buttons';
import { TenderDialog } from '../tender-dialog/tender-dialog';
import { BasketLines } from '@features/pos/shared/basket-lines/basket-lines';
import { CounterTray, type PricedEntry } from '../shared/counter-tray/counter-tray';
import { CounterpartyPicker } from '@shared/counterparties/counterparty-picker/counterparty-picker';
import {
  lastEntered,
  toItemRows,
  toTenderRows,
  type BasketRowContext,
  type BasketRows,
  type Entered,
} from '@features/pos/shared/basket-lines/basket-rows';
import {
  type DraftItem,
  type DraftTender,
  fineGramsOf,
  kindOfItem,
  kindOfTender,
  type PieceArrival,
  type ScannedPiece,
  tenderIcon,
  tenderOfSubstance,
  tenderTone,
  tenderValuableKind,
  SaleDraft,
  settlesAtABank,
  TENDER_ORDER,
} from '../shared/sale-draft';
import { type ShopPriceReader } from '../shared/rate-renewal';
import { RateRenewalFlow } from '../shared/rate-renewal-flow';
import { kindOfProduct, kindOfValuable } from '../shared/sale-kind';
import { valuableQuery } from '../shared/valuable-quote';

/**
 * One sentence per state a piece can be refused in, keyed by the state itself.
 *
 * <p><b>A total `Record`, not a switch with a default.</b> The four refusals used to collapse into
 * one message meaning "not Active", which told the seller nothing they could act on: a draft is
 * published, an archived piece reactivated, a binned one restored, a sold one freed by cancelling
 * its fiş — four different next steps behind one sentence that named none of them.</p>
 *
 * <p>Written as a record over {@link ProductState} so a member added to the enum fails this build
 * rather than falling into a bucket that says nothing — the same reason `PRODUCT_STATE_KEY` in
 * `product-helpers` is a record. `Active` is excluded by the type: it is the one state that sells,
 * so a key for it could only ever be unreachable.</p>
 */
const UNSELLABLE_KEY: Record<Exclude<ProductState, 'Active'>, string> = {
  Draft: 'sale.scanError.draft',
  Archived: 'sale.scanError.archived',
  Deleted: 'sale.scanError.binned',
  Sold: 'sale.scanError.alreadySold',
};

/**
 * A scanned piece nothing could price, held while the seller is asked for its price: the piece, and
 * what its scan had already settled for the moment it goes in.
 */
interface UnpricedArrival extends PieceLanding {
  readonly piece: ScannedPiece;
}

/** What a scanned piece settles besides its line, once it is in the basket. */
interface PieceLanding {
  /** The drawer the piece is sold through — see `SaleDraft.drawerFor`. */
  readonly drawerId: number;
  /** Typed rather than swept: its code is still in the box, to be cleared once it is answered. */
  readonly typed: boolean;
}

/**
 * Which sell-side dialog is open, on what, and why.
 *
 * <p>Lines go in from the trays, so a dialog is for what a tap cannot say. It reopens a row to argue
 * its price (`index`), or opens a new line on a valuable the board could not price (`start`), and the
 * union keeps the two apart from a barcoded piece, which has its own one-field form — opened on a
 * row of the basket, or on a scanned piece nothing could price (`unpriced`), which is not in the
 * basket until that form is saved. Which one is open is part of the same value as the row it holds,
 * because they are the same fact.</p>
 */
type ItemEdit =
  | {
      readonly dialog: 'valuable';
      readonly kind: ValuableKind;
      readonly index: number | null;
      readonly start: ValuableEntry | null;
    }
  | { readonly dialog: 'product'; readonly index: number; readonly unpriced: null }
  | { readonly dialog: 'product'; readonly index: null; readonly unpriced: UnpricedArrival };

/**
 * The takings side has one dialog: a row being corrected (`index`), an unpriced tile (`start`), or a
 * new card or wire (neither).
 */
interface TenderEdit {
  readonly kind: TenderKind;
  readonly index: number | null;
  readonly start: ValuableEntry | null;
}

/**
 * One reason "fişi tamamla" will not go that the seller can fix, as the bar says it.
 *
 * <p>The tone is a whole class name, never built by interpolation: Tailwind's scanner reads source,
 * not output. A figure typed and not added is a warning — the seller is mid-way through something —
 * and the rest are refusals.</p>
 */
interface Blocker {
  readonly key: string;
  readonly params?: Readonly<Record<string, string>>;
  readonly tone: 'text-accent-warn' | 'text-accent-error';
}

/**
 * ⭐ The counter screen — the one the whole phase is for.
 *
 * <p>Two baskets: what the customer is taking away, and what they are handing over. A jeweler runs
 * both at once — "100.000'lik seti aldı, 30.000'lik hurda verdi, 50.000 nakit verdi" — and the number
 * between them is the sale. That number is always on screen, because it is what the seller looks at
 * while their other hand is on the scale.</p>
 *
 * <p><b>The trays add, the fiş shows.</b> On a phone the trays take turns behind a switch, the fiş of
 * both baskets sits under them, and the number with the button is a bar pinned to the bottom. On a
 * desk both trays are on screen and the fiş is a column pinned beside them with the number and the
 * button at its foot — so a tap's line is in view the moment it lands, and nothing moves under the
 * tiles. Either way the sale is read without switching anything.
 * Not a table either way: a basket line is a name, a quantity in its own unit and a total, and three
 * of those are not columns worth sorting.</p>
 *
 * <p>Nothing reaches the server until "fişi tamamla". The basket is on the phone, which is why the
 * backend has no draft status — a closed tab loses a basket rather than leaving a drawer movement
 * that nobody can explain.</p>
 */
@Component({
  selector: 'app-pos-screen',
  imports: [
    BasketLines,
    BelowCostDialog,
    ButtonDirective,
    CounterpartyPicker,
    EmptyState,
    Explain,
    FloatLabel,
    FormsModule,
    GuideDrawer,
    InputText,
    CounterTray,
    ItemDialog,
    LoadError,
    Message,
    NgTemplateOutlet,
    PageHeader,
    ProductLineDialog,
    PureGoldRate,
    RouterLink,
    Select,
    SelectButton,
    SettlementPipe,
    Skeleton,
    TenderDialog,
    VaultContentsDrawer,
    Card,
  ],
  templateUrl: './pos-screen.html',
  styles: `
    /* The phone's confirmation of a line entered: in, held long enough to read at arm's length, out.
       It floats over the tray's lowest row, so it is gone before the eye needs that row back. */
    @keyframes entered-toast {
      0% {
        opacity: 0;
        transform: translateY(0.5rem);
      }
      8%,
      75% {
        opacity: 1;
        transform: none;
      }
      100% {
        opacity: 0;
      }
    }

    @keyframes entered-toast-still {
      0% {
        opacity: 0;
      }
      8%,
      75% {
        opacity: 1;
      }
      100% {
        opacity: 0;
      }
    }

    .entered-toast {
      opacity: 0;
      animation: entered-toast 2.4s ease-out;
    }

    @media (prefers-reduced-motion: reduce) {
      .entered-toast {
        animation-name: entered-toast-still;
      }
    }
  `,
})
export class PosScreen {
  private readonly vaultsApi = inject(VaultsService);
  private readonly productsApi = inject(ProductsService);
  private readonly currentAccountsApi = inject(CurrentAccountsService);
  private readonly salesApi = inject(SalesService);
  private readonly valuations = inject(ValuationsService);
  private readonly toast = inject(ToastHelper);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly locale = inject(LOCALE_ID);
  // What a scan waiting for the dialogs to close is tied to, so the wait ends with the screen.
  private readonly injector = inject(Injector);
  // What says the till has been left: a scan's own requests are awaited against it — `addProduct`.
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  // The catalog has to be in flight before the first coin line paints, or it renders as "unknown".
  // Not read here directly — `namer` is what reads it.
  private readonly catalog = inject(GoldCoinCatalog);

  // Names every basket row's quantity in the unit that row is counted in. The one place that knows
  // whether "100" means pieces, grams or dollars.
  private readonly namer = inject(ValuableNamer);

  // Declared before `draft`, whose drawer falls back to it.
  private readonly rememberedDrawer = inject(RememberedDrawer);

  /**
   * The basket, denominated in the shop's own money.
   *
   * <p>`preferredCurrency` is passed in rather than defaulted inside {@link SaleDraft}, which is what
   * it used to be: a `signal('TRY')` nothing ever wrote to. Every fiş a USD or EUR shop completed was
   * therefore written to the ledger as lira — `CompleteSaleDocumentCommand.currency` is read straight
   * off this — while the summary screen printed those same figures under a dollar sign.</p>
   *
   * <p>The vault list is passed as a closure rather than `this.vaults` itself: `vaults` is declared
   * further down this class, so reading the field directly here — before its own initializer has
   * run — would capture `undefined`. The closure defers that read until {@link SaleDraft.vaultId}'s
   * `linkedSignal` actually evaluates it, by which point every field is set.</p>
   *
   * <p>The third argument is how the basket opens its rate lock. It awaits the request rather than
   * handing back an observable: the basket shares one open between everyone who asks while it is in
   * flight, and a promise is one request however many are waiting on it.</p>
   */
  protected readonly draft = new SaleDraft(
    inject(LookupData).preferredCurrency,
    () => this.vaults(),
    () => lastValueFrom(this.valuations.openRateLock()),
    this.rememberedDrawer.id,
  );

  /** Which tray the phone is showing. On a desk both are on screen and this is not read. */
  protected readonly basket = signal<Basket>('items');

  protected readonly tone = BASKET_TONE;
  /**
   * Whether to offer the "create a drawer" way out.
   *
   * `isTenantAdmin`, not `isAnyAdmin`: `/my-vault/manage` sits behind `adminGuard`, which reads
   * exactly this role. A SuperAdmin would see the button and be bounced to `/home` — the button has
   * to mean what the guard means or it is a dead end.
   */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  /**
   * The giving grid — what the drawer hands over — with anything it is out of greyed rather than
   * merely refused later.
   *
   * <p><b>Gold is here at one karat.</b> {@link GIVEN_VALUABLE_KINDS} carries the same buttons the
   * taking grid does bar unbarcoded jewellery, but its gold tray holds gram altın alone: a shop takes
   * gold in at any karat and hands it out at 24 ayar. A drawer of nothing but 22 ayar has no gold to
   * give, so the button greys — see `kindsInStock`.</p>
   *
   * <p>The coarsest of the three gates, and the first one a seller meets: a kind is closed off only
   * when every row under it is empty, because pressing it would otherwise open a tray of nothing but
   * "kasada yok". The tray takes it from there per coin and per karat, and the amount box and the row's
   * "+" per line.</p>
   */
  protected readonly itemButtons = computed<KindButton<ValuableKind>[]>(() => {
    const stocked = kindsInStock(this.activeVault(), this.stockBasket());

    return sortedByLabel(
      GIVEN_VALUABLE_KINDS.map((value) => ({
        ...valuableKindButton(value, this.t(kindLabelKey(value))),
        disabled: !stocked.has(value),
      })),
      this.locale,
    );
  });

  protected readonly hasGreyedItemButton = computed(() =>
    this.itemButtons().some((button) => button.disabled),
  );

  /**
   * The tender buttons: substances A–Z, then the two rails.
   *
   * <p><b>A fixed-cost fiş shows money only.</b> A watch may not be paid for in gold, sarrafiye or
   * silver bars — the shop would be taking metal against a lira cost, and the server refuses the fiş — so
   * those three buttons leave the grid while a watch is in the basket, and come back when it goes.
   * On a gold or a silver fiş the other metal stays, and pressing it says why it cannot be taken.</p>
   *
   * <p><b>Substances first, then the rails.</b> Kart and Havale are appended rather than sorted in
   * among the metals, so the row a seller reaches for over-the-counter value stays contiguous and the
   * kinds this grid shares with the giving one keep the same relative order in both.</p>
   *
   * <p>Collated in the language on screen rather than reordering {@link TENDER_ORDER}, which could
   * only be alphabetical in one of the three — see {@link sortedByLabel}.</p>
   */
  protected readonly tenderButtons = computed<KindButton<TenderKind>[]>(() => {
    const buttons = TENDER_ORDER.filter(
      (value) => !this.takesMoneyOnly() || kindOfTender({ tenderKind: value }) === null,
    ).map((value) => ({
      value,
      label: this.t(kindLabelKey(value)),
      icon: `${tenderIcon(value)} ${tenderTone(value)}`,
    }));

    return [
      ...sortedByLabel(
        buttons.filter((b) => !settlesAtABank(b.value)),
        this.locale,
      ),
      ...sortedByLabel(
        buttons.filter((b) => settlesAtABank(b.value)),
        this.locale,
      ),
    ];
  });

  /** Whether the basket is a fixed-cost fiş, which takes money and nothing else. */
  protected readonly takesMoneyOnly = computed(() => this.draft.kind() === 'FixedCost');

  // ── The drawer everything moves through ──────────────────────────────
  // Toast suppressed: the template shows this failure inline, and without this the same failure
  // would hit the seller twice.
  private readonly vaultsResource = rxResource({
    params: () => ({}),
    stream: () => this.vaultsApi.getMyVaults(suppressErrors()),
  });

  /**
   * `hasValue()`, not `value() ?? []`.
   *
   * <p>In Angular 22 a resource's `value()` <b>throws</b> `ResourceValueError` while the resource is
   * in an error state — `??` never runs, because there is no value to be nullish. The throw happens
   * inside change detection, which aborts the render: the screen froze on its skeleton and the error
   * panel below never appeared. Measured, not guessed — the request was failed on purpose and this is
   * what the console said.</p>
   */
  protected readonly vaults = computed<VaultSummaryDto[]>(() =>
    this.vaultsResource.hasValue() ? this.vaultsResource.value() : [],
  );

  protected readonly activeVault = computed(
    () => this.vaults().find((v) => v.id === this.draft.vaultId()) ?? null,
  );

  /**
   * The drawers by name, with the store beside each once they span more than one — an admin looking
   * across two branches has to see which one a sale will be rung up in before it is.
   */
  protected readonly vaultOptions = computed(() => {
    const vaults = this.vaults();
    const acrossStores = new Set(vaults.map((v) => v.storeId)).size > 1;

    return vaults.map((v) => ({
      id: v.id,
      label: acrossStores && v.storeName ? `${v.name} · ${v.storeName}` : v.name,
    }));
  });

  /** A drawer picked by hand: this fiş moves through it, and this counter starts on it next time. */
  protected chooseVault(vaultId: number | null): void {
    this.draft.vaultId.set(vaultId);
    this.rememberedDrawer.remember(vaultId);
  }

  /**
   * What the drawer can still hand out — its balances less what the basket has already promised.
   *
   * <p>The one source for all three refusals on the sell side: the kind buttons, the coin and karat
   * selects inside the dialog, and the quantity on a line. Computed here because this is the only
   * place that holds both halves of the subtraction, and passed down rather than re-derived so the
   * three can never disagree about what is left.</p>
   *
   * <p>Not a substitute for the server's own check — two sellers on one drawer will still race, and
   * `Vault.InsufficientQuantity` is what settles that. This is about the seller who never had a
   * chance: the one who filled in four fields against a drawer that was empty the whole time.</p>
   */
  protected readonly stock = computed(() => vaultStock(this.activeVault(), this.stockBasket()));

  /**
   * The basket as the drawer sees it: every row except the one being corrected.
   *
   * <p>{@link vaultStock} subtracts what the basket has already promised, so a row counted while it
   * is open is measured against itself " — three çeyrek in the basket leave nothing on hand, and
   * the cap then refuses to let the seller change them to two. Leaving the row out is what makes
   * editing mean "what if this line were different" rather than "what if it were added again".</p>
   */
  private readonly stockBasket = computed(() => {
    const editing = this.editingItemIndex();
    const lines = this.draft.items();

    return editing === null ? lines : lines.filter((_, i) => i !== editing);
  });

  /**
   * Which of the four screens to draw, resolved in one place so the template never renders two of
   * them in sequence.
   *
   * <p>The bug this replaces: "no drawer" was `!isLoading() && vaults().length === 0`, which is false
   * while the list is in flight — so the counter painted in full, baskets and all, and a beat later
   * swapped itself for "you need a drawer". The seller saw a working till flicker into a refusal.
   * Absence of data is not the same fact as data showing nothing, and only `hasValue()` can tell them
   * apart; `isLoading()` cannot, because it is also false before the request has gone out.</p>
   *
   * <p>Loading is therefore its own screen with its own skeleton. Nothing usable is shown until the
   * answer is known.</p>
   */
  protected readonly gate = computed<'loading' | 'error' | 'none' | 'ready'>(() => {
    if (this.vaultsResource.error()) return 'error';
    if (!this.vaultsResource.hasValue()) return 'loading';

    return this.vaults().length === 0 ? 'none' : 'ready';
  });

  protected reloadVaults(): void {
    this.vaultsResource.reload();
  }

  /**
   * The phone bar's own rendered height, so the basket panels above it can reserve exactly that
   * much space rather than a guessed constant. Zero on a desk, which has no bar. See
   * `pos-screen.html` for why a guess breaks.
   */
  private readonly actionBar = viewChild<ElementRef<HTMLElement>>('actionBar');
  protected readonly barHeight = signal(0);

  /**
   * Where the fiş goes. From `lg` up it is a column pinned beside the trays, lines and all; below it,
   * the lines are a card under the trays and the rest folds into a bar — see `pos-screen.html`.
   * The same edge as the sidebar's own, so the column never has to share a phone's width with it.
   */
  protected readonly isDesk = mediaQuerySignal(BREAKPOINT.atLeastLg);

  /** The seller unfolded the bar on a phone. */
  protected readonly barOpen = signal(false);

  /**
   * Every reason "fişi tamamla" will not go that the seller can fix, in the order they are said.
   *
   * <p><b>One list, read twice.</b> The open bar and the desk's column say all of them; a folded bar
   * says the first ({@link barHint}). Written as two `if` chains, the folded bar and the open one
   * could disagree about what was in the way. The rate is not among them: its control is never
   * folded.</p>
   *
   * <p>A figure typed in a tray's box and not added is not on the fiş, so the fiş waits for it. Silver
   * has no rate field to fall back on, so its refusal is said here rather than left to a toast after
   * the tap — see {@link residualUnpriceable}. And a fiş gives one thing and takes another: the same
   * valuable on both sides prices a trade that never happened — see `SaleDraft.givenAndTaken`.</p>
   */
  protected readonly blockers = computed<readonly Blocker[]>(() => {
    const blockers: Blocker[] = [];

    if (this.entryPending()) {
      blockers.push({ key: 'valuable.palette.pending', tone: 'text-accent-warn' });
    }
    if (this.needsCustomer()) {
      blockers.push({ key: 'sale.customerRequired', tone: 'text-accent-error' });
    }
    if (this.residualUnpriceable()) {
      blockers.push({ key: 'sale.residualUnpriceable', tone: 'text-accent-error' });
    }

    const assets = this.givenAndTaken();

    if (assets !== null) {
      blockers.push({ key: 'sale.givenAndTaken', params: { assets }, tone: 'text-accent-error' });
    }

    return blockers;
  });

  /**
   * The one sentence a folded bar still owes the seller — the first of {@link blockers}. Each is
   * answered in the part of the bar that is folded away, so the sentence is also the button that
   * unfolds it.
   */
  protected readonly barHint = computed(() => this.blockers().at(0) ?? null);

  constructor() {
    // The basket goes with the screen, and so does its lock, for good — ended, not released, and
    // the timer counting it down with it. A released holder hands an open that lands late to the
    // basket there is now, and opens another lock for it: `draft.reset()` on a live till. Here
    // there is no basket to come, and that was a second lock opened and held by a till nobody was
    // at.
    this.destroyRef.onDestroy(() => this.draft.rateLock.end());

    // ResizeObserver, not a signal read per row: the bar's height depends on which of several
    // independent conditions are showing (customer picked vs. search box, settled vs. not, a
    // credit warning, "needs customer"), and tracking each one here would silently drift the moment
    // a future row is added to the bar without this effect being remembered too. Watching the
    // rendered element is correct regardless of what made it taller or shorter.
    //
    // `read`, not the unphased default: an unphased afterRenderEffect runs in `mixedReadWrite`,
    // which the framework only tolerates when read and write cannot be split — this callback only
    // ever reads (`offsetHeight`; the ResizeObserver and the signal write are not DOM writes), so it
    // belongs in `read`. `onCleanup` is the effect's own — it fires before every re-run (the bar
    // unmounting) and on destroy, so a second `DestroyRef` for the same disconnect would be redundant.
    afterRenderEffect({
      read: (onCleanup) => {
        const el = this.actionBar()?.nativeElement;
        if (!el) {
          this.barHeight.set(0);
          return;
        }

        // Set synchronously off the just-rendered DOM so the very first paint already reserves the
        // right space — the observer's own first callback fires a frame later, which would
        // otherwise let the bar cover the basket for one frame on every mount.
        this.barHeight.set(el.offsetHeight);
        const observer = new ResizeObserver(() => this.barHeight.set(el.offsetHeight));
        observer.observe(el);
        onCleanup(() => observer.disconnect());
      },
    });

    // The document scrolls under a fixed bar, so "scroll this into view" has to know the bar is there:
    // a tray's amount box scrolled to the viewport's bottom edge landed behind it, and so does any field
    // the browser scrolls to on focus. `scroll-padding` on the scroller is what `scrollIntoView` and
    // focus scrolling both honour; it is this screen's to set and to take back when it leaves.
    afterRenderEffect({
      write: (onCleanup) => {
        const root = this.document.documentElement;
        const height = this.barHeight();

        root.style.scrollPaddingBottom = height > 0 ? `${height + 16}px` : '';
        onCleanup(() => (root.style.scrollPaddingBottom = ''));
      },
    });
  }

  // ── Scanning ─────────────────────────────────────────────────────────
  /** What the seller typed. The reader does not come through here — see {@link scanner}. */
  protected readonly typedCode = signal('');

  /**
   * The one scan surface on this screen, covering the HID reader and the camera alike.
   *
   * <p>This used to be a bare `<input>` with `(keyup.enter)`, which works only while that box
   * happens to hold focus: a trigger pulled with the customer-search field focused, or with
   * nothing focused at all, was simply lost. The reader is a keyboard, and who owns the keyboard
   * is a question no single screen can answer — {@link ScannerHub} answers it for all of them.</p>
   *
   * <p><b>`intercept` stays off, deliberately.</b> Intercepting swallows every character and Enter
   * while focus is outside a text field. The kiosk and the transfer dialog can afford that — they
   * are scan surfaces with nothing else on them — but this screen is made of buttons: the kind
   * grid, the per-line edit and remove, and "fişi tamamla". Swallowing Space and Enter would take
   * the keyboard away from all of them. Keystrokes aimed at a text field are never treated as a
   * scan whatever this says, so the typed box below is safe either way.</p>
   *
   * <p>Silenced while one of this screen's own dialogs is up. They carry text fields and their own
   * buttons, and a piece read into the basket behind an open dialog is a line the seller never saw
   * arrive — the same failure `product-detail` records at length. Silenced while a fiş is on its
   * way, too: a basket that is being sealed takes no piece. Both are one rule,
   * {@link takesNoPiece}. That gate is asked as a code is accepted and no later: a code already
   * queued or in flight is held back by {@link addProduct} itself, which waits on the same rule.</p>
   *
   * <p><b>And silenced until the drawer list has landed.</b> Every piece is judged against the drawers
   * this seller can sell through — {@link SaleDraft.drawerFor} — and before the list arrives there
   * are none, so a piece would be refused for a reason that is not true. A list that has landed with
   * no drawer chosen is different: the piece's own store names one, and the scan goes ahead.</p>
   */
  protected readonly scanner = injectScanner({
    enabled: computed(() => this.gate() === 'ready' && !this.takesNoPiece()),
    handle: (code, source) => this.addProduct(code, source),
  });

  /**
   * A code handed over by another screen — product detail's "satış ekranında devam et" — bound from
   * `?scan=` by `withComponentInputBinding()`. It goes through {@link addProduct} like a swept
   * barcode, so every refusal a reader gets (sold, already basketed) applies; the one difference is
   * that it may move an empty till to the piece's store, see {@link SaleDraft.drawerFor}.
   */
  readonly scan = input<string>();

  /**
   * Hands {@link scan} to {@link addProduct} once the till can answer it, then drops it from the URL.
   *
   * <p><b>Waits for the drawer list</b>, for the reason {@link scanner} is silenced until then.</p>
   *
   * <p><b>Not through the scanner's queue.</b> The queue can only say "scanned" or "typed", and a
   * handed-over piece is neither: it names the piece rather than the counter, which is what lets it
   * move an empty till to the right store. It arrives once, as the screen opens, so there is no sweep
   * for it to be queued behind.</p>
   *
   * <p><b>Removed with `replaceUrl`</b>, so a refresh or a Back into this screen does not basket the
   * piece a second time — the parameter is an instruction, not a place.</p>
   */
  private readonly takeHandedOverCode = effect(() => {
    const code = this.scan();
    if (!code || this.gate() !== 'ready') return;

    untracked(() => {
      void this.addProduct(code, 'handedOver');
      void this.router.navigate([], {
        queryParams: { scan: null },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
    });
  });

  /**
   * Enter in the typed box goes through the same queue, so a scan mid-typing is not dropped.
   *
   * <p><b>The box is no longer cleared here.</b> It used to be emptied the moment the queue accepted
   * the code — before the lookup had said anything — so "bu barkod satılmış" left the seller with an
   * empty field and a code to type again from the tray, when a single wrong digit was all that was
   * between them and the right piece. Clearing is now the lookup's answer to give, and only when the
   * piece actually lands in the basket: see {@link addProduct}.</p>
   *
   * <p>Nothing is cleared on a refusal either — the box simply keeps what is in it. The one thing
   * that had to change alongside was the box itself: it is `readonly` while the queue works rather
   * than `disabled`, because disabling a focused element blurs it, and a code kept in a box the
   * seller has been thrown out of is only half the fix. See `pos-screen.html`.</p>
   */
  protected submitTypedCode(): void {
    const code = this.typedCode().trim();
    if (!code) return;

    if (!this.scanner.submit(code)) {
      this.toast.warn(
        this.t('validation.minLength', {
          field: this.t('sale.scanPlaceholder'),
          minLength: PRODUCT_CODE_MIN_LENGTH,
        }),
      );
    }
  }

  /**
   * Looks a code up and drops the piece straight in the basket, or says why it cannot.
   *
   * <p>No confirmation dialog: a jeweler scans, and a step between the reader and the basket is two
   * taps per piece with a customer waiting. The price arrives from the product's own pricing and is
   * corrected on the line — see {@link editItem}.</p>
   *
   * <p><b>The scan endpoint, not the product list.</b> This screen used to call
   * `getProducts({ ProductCode })`, which is `LIKE '%code%'` ordered newest-first and taken one row
   * deep: typing `blz` silently basketed whichever `BLZ-…` was created last, and a `CustomBarcode`
   * or a QR ShortCode matched nothing at all. `scanProduct` matches `Code`, `CustomBarcode` and
   * ShortCode by equality, which is the only honest answer to "what did I just scan".</p>
   *
   * <p><b>No code type, deliberately.</b> The default keeps the lookup inside this tenant, and a
   * till has no use for anything else: another shop's ring cannot be sold here, so fetching it would
   * only put a stranger's catalogue on the counter before refusing it. Who produced the code stops
   * mattering once the reach is fixed " a ShortCode, a CustomBarcode and a product Code all resolve,
   * typed or swept, as long as the piece is ours.</p>
   *
   * <p>Awaited by the scanner, so a second piece swept a moment later queues behind this one rather
   * than being dropped. Imperative rather than an `rxResource` for the same reason the transfer
   * dialog gives: there is no current value of X here — the result is folded into the basket or
   * turned into a toast and forgotten, and a resource cannot be awaited.</p>
   *
   * <p><b>The piece can name the drawer.</b> A till with none chosen takes the piece's own store's,
   * and a handed-over piece may move an empty till there — written only once the piece is in, so a
   * refused one leaves the drawer as it was. The rule is {@link SaleDraft.drawerFor}'s.</p>
   *
   * <p><b>The lock comes first.</b> The price that comes back is read on the basket's rate lock, so a
   * piece is priced on the same snapshot as everything already in the basket and as the fiş that
   * will seal it. On an empty basket that is a new lock; see {@link SaleDraft.lockForPricing}.</p>
   *
   * <p><b>A piece nothing can price is asked for, never added at zero.</b> With the feed silent the
   * lock holds no rate and the server answers a price of 0, which is no price — `labelOfPiece`.
   * Every refusal above still comes first; then the basket says what the piece needs
   * ({@link SaleDraft.enterPiece}), and for one with no price the piece's own dialog opens on an
   * empty box. Saved, it goes in at the figure typed ({@link onProductLineSaved}); closed, nothing
   * was added and nothing is said.</p>
   *
   * <p><b>One dialog at a time, and no line behind one.</b> The reader is silenced while a dialog is
   * up, but only as a code is accepted: one already on its way — queued behind another, or in
   * flight when the seller opened a dialog — arrives all the same. So a piece is judged only once
   * no dialog is open, against the basket as it is by then, exactly as if it had just been scanned.
   * And the scan that asks a price does not settle until its question has closed, saved or not:
   * the scanner's queue holds whatever was swept after it. Settling as the dialog opened let the
   * next piece in the queue take the question's place — the first piece gone with nothing said —
   * or land in the basket behind it.</p>
   *
   * <p><b>And no line into a basket that is being sealed.</b> A piece whose answer arrives while a
   * fiş is on its way waits the same way ({@link takesNoPiece}), and is judged against the basket
   * there is once {@link complete} has let go of it. Every piece comes through here — the reader's,
   * the typed box's, and the one handed over by another screen, which never sees the scanner's
   * gate — so the wait is here rather than at any one of their doors.</p>
   *
   * <p><b>And nothing at all once the till has been left.</b> The basket and its lock go with the
   * screen. A scan whose answer landed afterwards found the lock released, took that for a basket
   * that had moved on, opened a lock from a screen that was gone and read the piece again on it —
   * and could toast a refusal over whatever screen was open by then. So each of its own requests,
   * the lock and the lookup, is awaited through {@link whileOnScreen}: an answer that lands after
   * the till was left never resumes this — the re-read, which comes back through here, included —
   * exactly as its waits on {@link whenFalse} never do. And the lock is ended there, not released
   * (`RateLockHolder.end`): a re-read whose turn comes in the very moment the till is left still
   * asks for its lock — the ask is made before {@link whileOnScreen} looks — and is asked of a
   * holder that opens nothing and never answers.</p>
   */
  private async addProduct(code: string, source: PieceArrival, reread = false): Promise<void> {
    const rateLockId = await whileOnScreen(this.pricingLock(), this.destroyRef);
    if (rateLockId === null) return;

    try {
      // Suppressed: every failure below is reported here. Without it a 404 on an unknown code hits
      // the seller twice — the interceptor's toast, then this one.
      const product = await whileOnScreen(
        lastValueFrom(this.productsApi.scanProduct(code, { rateLockId }, suppressErrors())),
        this.destroyRef,
      );

      // Read again after every wait, and nothing awaited from here to the line going in or the
      // question going up: two pieces can be let through by the same closing dialog, and the
      // second has to find the first one's question open.
      while (this.takesNoPiece()) await whenFalse(this.takesNoPiece, this.injector);

      // The basket left this lock while the price was in flight — see `SaleDraft.pricedOnHeldLock`.
      // Read once more, on the lock it holds now; a second miss is a failed scan, and the seller
      // sweeps again.
      if (!this.draft.pricedOnHeldLock(rateLockId)) {
        if (!reread) return await this.addProduct(code, source, true);

        this.toast.warn(this.t('sale.scanFailed', { code }));
        return;
      }

      const drawer = this.draft.drawerFor(product.storeId, source);
      const rejection = this.rejectionKey(product, drawer);
      if (rejection !== null) {
        // Named, not a bare refusal: with a reader in hand you are looking at the tray, not the
        // screen, and a line rewritten in place says nothing about which piece bounced. The branch
        // is named too, because "not this store" leaves the seller with a question and "Avcılar"
        // leaves them with a phone call or a transfer request.
        this.toast.warn(this.t(rejection, { code: product.code, store: product.storeName }));
        return;
      }

      const piece = pieceOf(product);
      // Non-null: `rejectionKey` refuses a piece no drawer can take.
      const landing: PieceLanding = { drawerId: drawer!.id, typed: source === 'typed' };

      switch (this.draft.enterPiece(piece, labelOfPiece(product.price))) {
        case 'entered':
          this.pieceLanded(landing);
          break;
        // A watch on a gold fiş, a silver bracelet on a gold one: refused at the tray, with the code
        // left in the box, rather than by the server once the customer has been told the total.
        case 'wrongKind':
          this.warnMixedKind(piece.productKind);
          break;
        // Nothing prices the piece on this lock. The seller is asked; the piece is not in yet —
        // and this scan is not over until they have answered, so the queue behind it waits.
        case 'needsPrice':
          this.openItemEdit({ dialog: 'product', index: null, unpriced: { piece, ...landing } });
          await whenFalse(this.anyDialogOpen, this.injector);
          break;
      }
    } catch (error) {
      // The server no longer knows the basket's lock — it restarted, or its ten minutes ran out
      // before ours did. Not a failed scan: the code stays in the box and the rate is what needs
      // doing.
      if (recordLapse(this.draft.rateLock, rateLockId, error)) {
        this.toast.warn(this.t('rate.renewFirst'));
        return;
      }

      // "Bulunamadı" is only true of a 404. Saying it about a dropped tunnel or a 500 sends the
      // seller to the tray to hunt for a barcode that is fine, when the answer is to sweep again.
      const missing = error instanceof HttpErrorResponse && error.status === 404;

      this.toast.warn(this.t(missing ? 'sale.productNotFound' : 'sale.scanFailed', { code }));
    }
  }

  /**
   * What a scanned piece settles once it is in the basket, whichever way it was priced.
   *
   * <p>On an ordinary scan the drawer written back is the one already chosen; it changes only when
   * the piece named one. Not remembered — the memory is for a drawer picked by hand.</p>
   *
   * <p>The typed box is cleared here and nowhere else: the piece is in the basket, so the code has
   * been answered.</p>
   */
  private pieceLanded({ drawerId, typed }: PieceLanding): void {
    this.draft.vaultId.set(drawerId);

    if (typed) this.typedCode.set('');
  }

  /**
   * Why this piece cannot go on the fiş, or null — as the message key that says so.
   *
   * <p>The same refusals `CompleteSaleDocumentCommand.LoadProductsAsync` gives, asked here so they
   * land on the piece being scanned rather than on the whole basket ten lines later. The backend
   * stays the authority — another seller can sell the ring between the scan and the tap — but the
   * seller who never had a chance is stopped at the tray.</p>
   *
   * <p><b>Every refusal names itself.</b> Draft, archived and binned used to share one bucket
   * defined by what it was not — "neither Active nor Sold" — and a bucket defined by exclusion can
   * never say what it is. The seller was told "satışa uygun değil" and left holding a piece with
   * nothing to act on, while each of those states has a different one-step answer. The state was
   * known right here and thrown away; {@link UNSELLABLE_KEY} is where it goes instead.</p>
   *
   * <p><b>"Wrong store" only when there is a store to be wrong about.</b> It used to compare the
   * piece against `activeVault()?.storeId`, which is `undefined` on a till with no drawer chosen — an
   * admin's till across two branches opens that way — so every piece was "bu kasanın mağazasında
   * değil", naming the very store it belonged to. No drawer the piece can name is its own refusal,
   * and it says what to do.</p>
   */
  private rejectionKey(product: ProductDto, drawer: VaultSummaryDto | null): string | null {
    // By product id, not by code: the same piece is reachable through three different codes.
    if (this.draft.hasProduct(product.id)) return 'sale.scanError.duplicate';
    if (product.state !== 'Active') return UNSELLABLE_KEY[product.state];
    if (drawer === null) return 'sale.scanError.pickVault';
    // The tenant filter does not narrow to a store, so a seller could otherwise basket stock from
    // a branch they have never set foot in.
    if (product.storeId !== drawer.storeId) return 'sale.scanError.wrongStore';

    return null;
  }

  // ── Customer ─────────────────────────────────────────────────────────

  /**
   * The picked customer's limit and open balances — asked the moment a name goes on the fiş, so the
   * answer is on screen before the residual is agreed out loud. Not suppressed: this fetch has no
   * inline error state, so the toast is its only report, and {@link creditWarning} simply stays
   * silent.
   */
  private readonly creditStanding = rxResource({
    params: () => {
      const id = this.draft.customer()?.id;

      return id === undefined ? undefined : { id };
    },
    stream: ({ params }) => this.currentAccountsApi.getCreditStanding(params.id),
  });

  /**
   * A flag, not a block — the balances list's own rule ({@link exceedsCreditLimit}), asked
   * prospectively: the balance this fiş would leave, against the customer's limit in the residual's
   * own unit.
   *
   * <p>Null whenever there is no answer: no debt on this fiş, the limit kept in a different unit,
   * the gram rate not in yet, or the standing fetch failed. A warning that cannot be computed must
   * never block the sale, which is also why `canComplete` does not read it.</p>
   */
  protected readonly creditWarning = computed(() => {
    if (this.draft.currentAccountAmount() <= 0 || !this.creditStanding.hasValue()) return null;

    const { creditLimit, creditLimitUnit, balances } = this.creditStanding.value();
    const unit: SettlementUnit = this.draft.currentAccountUnit() ?? this.draft.currency();
    const residual = isMetalUnit(unit) ? this.residualInGrams() : this.draft.currentAccountAmount();

    if (creditLimit == null || residual === null) return null;

    const balance = balances.find((b) => b.unit === unit)?.balance ?? 0;
    const prospective = balance + residual;

    if (!exceedsCreditLimit(creditLimit, creditLimitUnit, unit, prospective)) return null;

    return {
      prospective: formatSettlement(prospective, this.locale, unit),
      limit: formatSettlement(creditLimit, this.locale, unit),
    };
  });

  /**
   * The picked customer's open balances, handed to the picker so they stay on screen for the rest
   * of the fiş. Same read as {@link creditWarning} uses, so the strip and the warning cannot
   * disagree about what somebody owes.
   *
   * <p><c>null</c>, not an empty array, while the read is in flight: the picker prints what the pick
   * already knew until this answers, and an empty array would tell it the customer owes nothing.</p>
   */
  protected readonly openBalances = computed(() =>
    this.creditStanding.hasValue() ? this.creditStanding.value().balances : null,
  );

  /**
   * The has gümüş gram rate, fetched only while the seller is carrying the residual in silver.
   *
   * <p><b>The rate the fiş will be sealed at</b> — asked on the basket's rate lock, the snapshot the
   * completing handler seals from. The gold rate needs no fetch of its own: `PureGoldRate` already
   * holds it and reports it as {@link goldRateInForce}.</p>
   *
   * <p>On the held lock, lapsed or not, for `PureGoldRate.rateLockId`'s reason: the figure the
   * seller read out stays the one on screen until the rate is renewed.</p>
   */
  private readonly silverRate = rxResource({
    params: (): GetCounterRateParams | undefined =>
      this.draft.currentAccountUnit() === 'PureSilverGram'
        ? {
            Metal: 'Silver',
            Currency: this.draft.currency(),
            RateLockId: this.draft.rateLock.id() ?? undefined,
          }
        : undefined,
    stream: ({ params }) =>
      this.valuations
        .getCounterRate(params)
        .pipe(reportingRefusal((id) => this.draft.rateLock.refuse(id), params.RateLockId)),
  });

  /**
   * The rate the residual will actually be converted at, resolved in the server's own order: the rate
   * in force — the market's, on the basket's rate lock — and, for gold only, in its absence the figure
   * the counter typed.
   *
   * <p><b>Silver has nothing to fall back to</b> — the counter has nowhere to type a silver rate, so a
   * residual carried in silver with nothing in force is unpriceable; see {@link residualUnpriceable}
   * for what the screen does about that.</p>
   *
   * <p>`null` when the residual is not carried in metal at all, which needs no rate — and `null`
   * rather than a zero, which `fineGramsOf` would divide by. A zero typed in the rate box does not
   * get this far: `PureGoldRate` reports it as no rate at all (`declaredRate`). The guard here is
   * for a zero from anywhere else, and is not that rule's keeper.</p>
   */
  private readonly residualRate = computed(() => {
    const unit = this.draft.currentAccountUnit();

    const rate =
      unit === 'PureGoldGram'
        ? this.goldRateInForce()
        : unit === 'PureSilverGram' && this.silverRate.hasValue()
          ? this.silverRate.value().gramRate
          : null;

    return rate !== null && rate > 0 ? rate : null;
  });

  /**
   * What the residual comes to in grams, or null while there is no rate or no metal chosen.
   *
   * The number the seller is actually agreeing out loud — "kalan 4,58 gram" — so it has to be on the
   * screen before they tap, not on the fiş afterwards.
   */
  protected readonly residualInGrams = computed(() => {
    const rate = this.residualRate();

    return rate === null ? null : fineGramsOf(this.draft.currentAccountAmount(), rate);
  });

  /**
   * Whether this fiş asks for a residual in silver while nothing can price silver.
   *
   * <p>`CompleteSaleDocumentCommand.ResolveResidual` refuses that outright, because a debt has
   * to be sized in something and guessing would invent one. The screen has to know it before the
   * tap: "Fişi tamamla" enabled onto a refusal is a red toast after the seller has already told the
   * customer the sale is done, which is the shape `sale-draft.canComplete` exists to avoid.</p>
   *
   * <p><b>Silver only, and gold deliberately absent.</b> Gold is covered by {@link rateSatisfied} —
   * the rate control offers the counter a field the moment nothing is in force, so a has residual is
   * priceable exactly when the fiş is sealable at all, and that is the whole point of the branch.
   * Silver has no field to type it in, so the honest answer is to say so here rather than to enable a
   * button for a write the server will refuse.</p>
   */
  protected readonly residualUnpriceable = computed(() => {
    if (this.draft.isSettled() || this.draft.currentAccountUnit() !== 'PureSilverGram')
      return false;

    return this.residualRate() === null;
  });

  /**
   * What the residual may be carried in: the document's own money, or has in the fiş's own metal —
   * has altın on a gold fiş, has gümüş on a silver one.
   *
   * <p>Empty on a fixed-cost fiş, whose debt can only be money, so the template offers no choice at
   * all. Offered only while there is a residual — a settled fiş carries nothing, and
   * `SaleDraft.currentAccountUnit` sends nothing for it whatever the toggle last said.</p>
   */
  protected readonly residualUnitOptions = computed(() => {
    const metal = this.draft.residualMetal();

    return metal === null
      ? []
      : [
          { value: false, label: this.t(`settlementUnit.${this.draft.currency()}`) },
          { value: true, label: this.t(`settlementUnit.${metal}`) },
        ];
  });

  /**
   * The residual in has, as the seller reads it out — "≈ 4,580 has", "≈ 76,333 has gümüş" — or null
   * while there is no rate or the debt stays in money.
   */
  protected readonly residualPreview = computed(() => {
    const grams = this.residualInGrams();
    const unit = this.draft.currentAccountUnit();

    return grams === null || unit === null || !isMetalUnit(unit)
      ? null
      : formatFine(grams, unit, this.locale, this.t);
  });

  /**
   * True when the basket does not settle and nobody's name is on it.
   *
   * The one refusal a seller meets often, so it is shown as a hint under the total rather than as a
   * toast after the tap — veresiye with nobody's name on it is a debt the shop cannot collect.
   */
  protected readonly needsCustomer = computed(
    () => !this.draft.isSettled() && this.draft.customer() === null,
  );

  // ── Lines ────────────────────────────────────────────────────────────
  // A line goes in from the tray under its basket's kind buttons, at the board's price, with no dialog.
  // A dialog opens only for what a tap cannot say: a row's price being argued, a card's terms or a
  // wire's account, and a tile the board had no price for.

  /**
   * What each basket's dialogs are doing, as one value each.
   *
   * <p><b>Open-ness and the row being corrected are the same fact, so they are one signal.</b> They
   * used to be two, and nothing kept them in step: every way of leaving a dialog <i>except</i> saving
   * — Esc, the X, the backdrop — wrote only the boolean, so the index stayed behind. {@link
   * stockBasket} goes on excluding that row from the drawer for the rest of the session, so the till
   * reports stock it has already promised and lets the seller oversell it; the fiş is then refused by
   * the server with the customer already waiting.</p>
   *
   * <p>Null is closed, and closing is a single write that cannot leave anything behind.</p>
   */
  private readonly itemEdit = signal<ItemEdit | null>(null);
  private readonly tenderEdit = signal<TenderEdit | null>(null);

  protected readonly itemDialogVisible = computed(() => this.itemEdit()?.dialog === 'valuable');
  protected readonly productLineDialogVisible = computed(
    () => this.itemEdit()?.dialog === 'product',
  );
  protected readonly tenderDialogVisible = computed(() => this.tenderEdit() !== null);

  /**
   * The kind each dialog opens on. The fallbacks are never read — a dialog only renders while its own
   * branch is live — but `[kind]` is required, and a required input wants a value even while unseen.
   */
  protected readonly activeItemKind = computed<ValuableKind>(() => {
    const edit = this.itemEdit();

    return edit?.dialog === 'valuable' ? edit.kind : 'GoldCoin';
  });
  protected readonly activeTenderKind = computed<TenderKind>(
    () => this.tenderEdit()?.kind ?? 'Cash',
  );

  /** The valuable an unpriced tile opened a dialog on — see {@link ItemEdit}. */
  protected readonly itemStart = computed(() => {
    const edit = this.itemEdit();

    return edit?.dialog === 'valuable' ? edit.start : null;
  });
  protected readonly tenderStart = computed(() => this.tenderEdit()?.start ?? null);

  /**
   * True while any of this screen's dialogs is up: the three line dialogs, and the owner's loss
   * question. Half of {@link takesNoPiece}, and what the scan that asked a price waits on for its
   * own question to close — see {@link addProduct}.
   *
   * <p>The loss question counts. It was asked about the basket as it stood, so a piece that went in
   * behind it would be agreed to unseen; and a price question opening over it would be one dialog
   * taking another's place.</p>
   */
  protected readonly anyDialogOpen = computed(
    () => this.itemEdit() !== null || this.tenderEdit() !== null || this.belowCost() !== null,
  );

  /**
   * True while the basket takes no scanned piece: a dialog of this screen is up, or a fiş is on its
   * way. What silences the reader ({@link scanner}), and what a piece already on its way waits on
   * ({@link addProduct}) — one rule read in both places, so the two can never disagree about when
   * a piece may go in.
   *
   * <p><b>A basket that is being sealed takes no piece.</b> {@link complete} builds its command
   * from the lines as they stand, awaits the server, and resets the basket. A piece that landed in
   * between was wiped with the lines that were sold, and nothing was said beyond "sale completed";
   * or, when the answer was the owner's loss question, it sat in the basket under that question and
   * was sold by a "yes" that never listed it. Held back instead, it is judged against the basket
   * there is once the fiş has been answered — and what that is depends on the answer:</p>
   *
   * <ul>
   *   <li>sealed, and the screen left for the fiş: the wait ends with the screen and the piece is
   *       dropped, as any scan waiting when the till is left is;</li>
   *   <li>sealed, and the screen kept (the navigation did not happen): the basket is a fresh one on
   *       no lock, so the piece's price is read once more on the lock it takes;</li>
   *   <li>refused: the basket is as it was, and the piece is judged against it;</li>
   *   <li>the loss question: it goes up in the same synchronous stretch in which the fiş stops
   *       being on its way, so this never reads false in between and the piece goes on waiting
   *       behind the question. "Yes" sends the fiş again before the question closes, so the piece
   *       is still waiting when the basket it was not part of is sealed; "no" closes the question
   *       and the piece is judged against the basket the owner declined to sell.</li>
   * </ul>
   */
  private readonly takesNoPiece = computed(() => this.anyDialogOpen() || this.isCompleting());

  private readonly editingItemIndex = computed(() => this.itemEdit()?.index ?? null);
  private readonly editingTenderIndex = computed(() => this.tenderEdit()?.index ?? null);

  protected readonly editingItem = computed(() => {
    const index = this.editingItemIndex();

    return index === null ? null : (this.draft.items()[index] ?? null);
  });

  protected readonly editingTender = computed(() => {
    const index = this.editingTenderIndex();

    return index === null ? null : (this.draft.tenders()[index] ?? null);
  });

  /** The scanned piece the product dialog is asking a first price for, or null — see {@link ItemEdit}. */
  protected readonly unpricedPiece = computed(() => {
    const edit = this.itemEdit();

    return edit?.dialog === 'product' ? (edit.unpriced?.piece ?? null) : null;
  });

  /**
   * Every way out of a dialog lands here, save included — the dialogs close themselves and the
   * `visibleChange` that follows is the one event all of them share.
   *
   * <p>So it is also where the basket is told: what a line dialog asked of its lock was that
   * dialog's own, and goes as it closes (`SaleDraft.lineClosed`).</p>
   */
  protected closeItemEdit(open: boolean): void {
    if (open) return;

    this.itemEdit.set(null);
    this.draft.lineClosed();
  }

  protected closeTenderEdit(open: boolean): void {
    if (open) return;

    this.tenderEdit.set(null);
    this.draft.lineClosed();
  }

  /**
   * The lock a pricing action runs on, or null when it may not run — said to the seller here.
   *
   * <p>A lapsed lock under a filled basket is this screen's to say: nothing more is priced until
   * the rate is renewed. An open that failed has been reported by the interceptor already.</p>
   */
  private pricingLock(): Promise<string | null> {
    return this.lockOrSaid(this.draft.lockForPricing());
  }

  /** The lock `asked` of the basket, or null when it will not be had — said as above. */
  private async lockOrSaid(asked: Promise<string | null>): Promise<string | null> {
    try {
      return await asked;
    } catch (error) {
      if (isRateLockExpired(error)) this.toast.warn(this.t('rate.renewFirst'));

      return null;
    }
  }

  /**
   * Whether the basket's rate stops a tray's prices or a line dialog, said to the seller as it
   * does: a lock lapsed under lines stops every one of them, whether or not it shows a price.
   * Nothing more goes on that basket until the rate is renewed.
   */
  private refusedAsStale(): boolean {
    if (!this.draft.rateStale()) return false;

    this.toast.warn(this.t('rate.renewFirst'));
    return true;
  }

  /**
   * A tray opened — see `CounterTray.opened`: a pricing action whose prices arrive later.
   *
   * <p>Not awaited. The tray's board waits for the lock itself (`rateLockId` is null until it is
   * here), so the tray opens at once and its prices follow. It opens either way: over a basket
   * whose rate has to be renewed no lock is asked for, its tiles carry no price, and the seller
   * is told why.</p>
   */
  protected onTrayOpened(): void {
    if (!this.refusedAsStale()) void this.pricingLock();
  }

  /**
   * Whether a line dialog may open on `named` — the row it corrects, else the tile it was opened
   * from, else nothing — and the moment its lock is asked for, when it needs one.
   *
   * <p><b>Only a dialog that shows a price is a pricing action.</b> One on money in the fiş's own
   * currency — a wire, a card, lira over the counter — shows none and takes no lock as it opens: on
   * an empty basket that was a new lock for every press on "Havale". Which openings need a price,
   * and which lock the open dialog is then shown, is the basket's to say (`SaleDraft.lockForLine`,
   * `SaleDraft.lineLock`); the refusal over a lapsed rate is this screen's, and the same for both.
   * Pressed and cancelled, such a dialog has asked the server nothing; saved as the basket's first
   * line, the basket takes its own lock as the line lands — `SaleDraft.addTender`.</p>
   *
   * <p>The lock is not awaited: the dialog opens at once, and its quote waits for the lock
   * itself.</p>
   */
  private mayOpenLine(kind: ValuableKind, named: Pick<ValuableRef, 'currency'> | null): boolean {
    if (this.refusedAsStale()) return false;

    void this.lockOrSaid(this.draft.lockForLine(kind, named));
    return true;
  }

  /**
   * A dialog's quote wants a price and has been shown no lock to ask it on: a line opened on the
   * fiş's own money, and the seller has turned it to something that has a rate — or its lock would
   * not open, and the seller has pressed the retry beside its price. A pricing action like any
   * other, a moment after the opening — see `ValuableQuoteParams.lockNeeded`.
   *
   * <p><b>Nothing is said from here.</b> Which lock, and whether one may be taken at all, is the
   * basket's rule (`SaleDraft.lockForOpenLine`). A lock that would not open has been reported by
   * the interceptor; one that has lapsed under lines is said by the dialog itself, where its price
   * would be — "Kur eskidi" — and a toast over an open dialog would say it twice.</p>
   */
  protected onQuoteNeedsLock(): void {
    void this.draft.lockForOpenLine().catch(() => undefined);
  }

  /**
   * Opens a sell-side dialog. A valuable's goes through {@link mayOpenLine}; a barcoded piece's
   * asks the server nothing, and its figures are already on the line.
   */
  private openItemEdit(edit: ItemEdit): void {
    if (edit.dialog === 'valuable') {
      const row = edit.index === null ? null : this.draft.items()[edit.index];

      if (!this.mayOpenLine(edit.kind, row ?? edit.start?.ref ?? null)) return;
    }

    this.itemEdit.set(edit);
  }

  /** As {@link openItemEdit}, for the takings side, where every dialog is a line's. */
  private openTenderEdit(edit: TenderEdit): void {
    const row = edit.index === null ? null : this.draft.tenders()[edit.index];

    if (!this.mayOpenLine(tenderValuableKind(edit.kind), row ?? edit.start?.ref ?? null)) return;

    this.tenderEdit.set(edit);
  }

  /**
   * What money at par opens on — in a tray's amount box and in a dialog alike: whatever has not been
   * settled yet.
   *
   * <p>Signed away — each basket is offered the shortfall that is <i>its</i> to close. A positive
   * residual is what the customer still owes, so it belongs in the tender basket; a negative one is
   * what the shop owes back, and that leaves as change on the sell side. Offering each side the
   * other's figure would pre-fill exactly the wrong number in the box that is hardest to notice.</p>
   *
   * <p>Null once the fiş settles: there is nothing outstanding to suggest, and a stale figure in the
   * box would be worse than an empty one. Anything that is not money in the document's own currency
   * declines it — see `seededQuantity` and `ValuableQuickAdd`.</p>
   */
  protected readonly tenderSuggestion = computed(() => {
    const residual = this.draft.currentAccountAmount();

    return residual > 0 ? residual : null;
  });

  protected readonly itemSuggestion = computed(() => {
    const residual = this.draft.currentAccountAmount();

    return residual < 0 ? -residual : null;
  });

  /** Whether each tray's amount box holds a figure not yet added — reported by the trays. */
  protected readonly itemsHolding = signal(false);
  protected readonly tendersHolding = signal(false);

  /**
   * A weight or an amount typed in a tray and not added. The fiş waits for it: a figure left in the
   * box is not on the basket, and sealing without it would put its value on the customer's cari.
   */
  protected readonly entryPending = computed(() => this.itemsHolding() || this.tendersHolding());

  /**
   * Asked as a tray button is pressed, so a silver tray never opens on a gold fiş — refused, with the
   * reason, before a single tile is tapped.
   */
  protected readonly admitsSubstance = (kind: ValuableKind): boolean =>
    this.admits(kindOfValuable(kind));

  /**
   * A tile tapped in the giving tray. The basket decides where it lands; this screen only says what
   * the basket could not do: a line of another fiş kind is refused aloud, and one the board had no
   * price for opens the dialog already naming it, for the seller to price by hand.
   */
  protected enterItem({ entry, price }: PricedEntry): void {
    const outcome = this.draft.enterItem(entry, price, this.namer.label(entry.ref));

    if (outcome === 'wrongKind') this.warnMixedKind(kindOfValuable(entry.ref.kind));
    if (outcome === 'needsPrice') {
      this.openItemEdit({ dialog: 'valuable', kind: entry.ref.kind, index: null, start: entry });
    }
  }

  /** As {@link enterItem}, for the taking tray. */
  protected enterTender({ entry, price }: PricedEntry): void {
    const outcome = this.draft.enterTender(entry, price, this.namer.label(entry.ref));

    if (outcome === 'wrongKind') this.warnMixedKind(kindOfValuable(entry.ref.kind));
    if (outcome === 'needsPrice') {
      // Taken under the tender spelled like its substance — see tenderOfSubstance.
      const kind = tenderOfSubstance(entry.ref.kind);

      if (kind !== null) this.openTenderEdit({ kind, index: null, start: entry });
    }
  }

  /**
   * A card or a wire — always its own dialog, because each names an account and a card its terms.
   * Money fits any fiş, so there is no kind to refuse here.
   */
  protected openRail(kind: TenderKind): void {
    this.openTenderEdit({ kind, index: null, start: null });
  }

  /** Whether a line of `incoming` kind may join the fiş, warning the seller when it may not. */
  private admits(incoming: SaleKind | null): boolean {
    const admitted = this.draft.admits(incoming);
    if (!admitted) this.warnMixedKind(incoming);

    return admitted;
  }

  /**
   * The counter's copy of `Sale.MixedKinds`, worded for the line that was just refused: "Altın fişi:
   * gümüş aynı fişe girmez." The server stays the authority and refuses the same basket itself.
   */
  private warnMixedKind(incoming: SaleKind | null): void {
    this.toast.warn(
      this.t('sale.mixedKinds', {
        fis: this.t(`sale.kind.${this.draft.kind()}`),
        goods: this.t(`sale.kindGoods.${incoming}`),
      }),
    );
  }

  /**
   * Reopens a sell-side row for correction, in whichever dialog knows how to ask about it.
   *
   * <p>A barcoded piece has one negotiable number and no quantity worth showing, so it gets its own
   * one-field dialog; everything else goes to the full line dialog, with the kind taken from the row
   * rather than from a button.</p>
   */
  protected editItem(index: number): void {
    const line = this.draft.items()[index];
    if (!line) return;

    this.openItemEdit(
      line.productId !== null
        ? { dialog: 'product', index, unpriced: null }
        : // Non-null for any row that is not a product: the two are exclusive, and the backend
          // refuses a line that is neither. `GoldCoin` is unreachable and keeps the type honest.
          { dialog: 'valuable', kind: line.kind ?? 'GoldCoin', index, start: null },
    );
  }

  protected editTender(index: number): void {
    const line = this.draft.tenders()[index];
    if (!line) return;

    this.openTenderEdit({ kind: line.tenderKind, index, start: null });
  }

  /** Appended, or written back over the row that was opened — the index is the whole difference. */
  protected onItemSaved(item: DraftItem): void {
    const index = this.editingItemIndex();

    if (index !== null) this.draft.updateItem(index, item);
    else if (!this.draft.addItem(item)) this.warnMixedKind(kindOfItem(item));

    this.itemEdit.set(null);
  }

  /**
   * The product dialog saved: a row's price corrected, or a scanned piece nothing could price given
   * the one the seller typed.
   *
   * <p>The second is the scan finishing, a dialog later: the piece goes in now, and settles what a
   * priced scan settles the moment it lands ({@link pieceLanded}). The basket is asked about the fiş
   * kind once more as it goes in — it was asked before the dialog opened, and it is the basket's
   * rule to hold, not this screen's to remember.</p>
   */
  protected onProductLineSaved(item: DraftItem): void {
    const edit = this.itemEdit();

    if (edit?.dialog !== 'product' || edit.unpriced === null) {
      this.onItemSaved(item);
      return;
    }

    if (this.draft.addItem(item)) this.pieceLanded(edit.unpriced);
    else this.warnMixedKind(kindOfItem(item));

    this.itemEdit.set(null);
  }

  protected onTenderSaved(tender: DraftTender): void {
    const index = this.editingTenderIndex();

    if (index !== null) this.draft.updateTender(index, tender);
    else if (!this.draft.addTender(tender)) this.warnMixedKind(kindOfTender(tender));

    this.tenderEdit.set(null);
  }

  /**
   * Dropping a row has to drop the edit pointing at it, or the pointer slides onto its neighbour.
   *
   * <p>Removal shifts every later index down by one, so an edit left behind now names a different
   * line — and the drawer's own cap, which excludes that index, would quietly stop counting the
   * wrong row.</p>
   */
  protected removeItem(index: number): void {
    this.draft.removeItem(index);
    this.itemEdit.set(null);
  }

  protected removeTender(index: number): void {
    this.draft.removeTender(index);
    this.tenderEdit.set(null);
  }

  /**
   * What the row builders need from this screen — see {@link BasketRowContext}.
   *
   * <p>A computed, so a row is rebuilt when the document's own money or the drawer changes and not on
   * every read of them. `namer` and `t` are stable for the screen's life.</p>
   */
  private readonly rowContext = computed<BasketRowContext>(() => ({
    currency: this.draft.currency(),
    locale: this.locale,
    namer: this.namer,
    t: this.t,
    stock: this.stock(),
  }));

  /**
   * The two baskets, with every decision already made.
   *
   * <p>The mapping itself lives beside {@link BasketRow} in `shared/basket-lines/basket-rows.ts`, not
   * here: it is a pure line → row function that this screen only happens to call, and keeping it here
   * meant the type and every producer of it sat in two files that had to be edited together — adding
   * `cardNote` took both.</p>
   */
  protected readonly itemRows = computed(() => toItemRows(this.draft.items(), this.rowContext()));

  protected readonly tenderRows = computed(() =>
    toTenderRows(this.draft.tenders(), this.rowContext()),
  );

  /**
   * The line the last change landed on — confirmed above the phone's bar, where the line itself is
   * under a tray and out of view, and said to a screen reader at every width. See {@link lastEntered}.
   * A linked signal for the previous rows it compares against; nothing writes to it.
   */
  protected readonly lastEntry = linkedSignal<BasketRows, Entered | null>({
    source: () => ({ items: this.itemRows(), tenders: this.tenderRows() }),
    computation: (rows, previous) =>
      lastEntered(previous?.source ?? null, rows, previous?.value ?? null),
  });

  /**
   * The colour "Kalan" is drawn in — the same rule the cari screens use, because it is the balance
   * this fiş would leave on the customer's account.
   *
   * Positive means they owe us, and a fiş the shop owes on is the direction a seller least wants to
   * misread; nought is muted, since a settled fiş has nothing to chase.
   */
  protected readonly balanceTone = balanceToneClass;

  // ── Renewing the rate ────────────────────────────────────────────────

  /**
   * Reads the shop's own price for a line on a named lock — what a renewal re-prices the basket
   * from. Suppressed: a renewal that fails says so once, for the line that failed, not once per
   * request.
   */
  private readonly shopPrices: ShopPriceReader = {
    // A server price that is not one — see `labelOfPiece` — is "nothing prices this piece".
    product: async (productId, rateLockId) =>
      labelOfPiece(
        (
          await lastValueFrom(
            this.productsApi.getProductById(productId, { rateLockId }, suppressErrors()),
          )
        ).price,
      ),
    valuable: async (ref, side, rateLockId) =>
      (
        await lastValueFrom(
          this.valuations.valueValuable(
            valuableQuery(ref, side, this.draft.currency(), rateLockId),
            suppressErrors(),
          ),
        )
      ).unitPrice,
  };

  /**
   * The basket's rate renewal: the tap, the question it may put, and the seller's answer. The whole
   * of the rule is `RateRenewalFlow`'s; this screen hands it the basket and a way to read prices,
   * and says its two reports in words.
   */
  protected readonly renewal = new RateRenewalFlow(this.draft, this.shopPrices, {
    lineNotRepriced: (line) => this.toast.warn(this.t('rate.renewFailed', { line: line.label })),
    interrupted: () => this.toast.warn(this.t('rate.renewInterrupted')),
  });

  /**
   * A tap on either "Kuru yenile". Not while a fiş is on its way: the lock it is being sealed on
   * must not move under it — both buttons are greyed for that moment, and this is the same rule
   * for anything that reaches here anyway.
   */
  protected renewRate(): void {
    if (this.isCompleting()) return;

    void this.renewal.renew();
  }

  // ── Completing ───────────────────────────────────────────────────────
  protected readonly isCompleting = signal(false);

  /**
   * The has-gram rate somebody at this counter typed, and nothing else — `null` for every fiş rung up
   * while the feed could speak, which is nearly all of them.
   *
   * <p>Written by `PureGoldRate`, which never puts the feed's own figure in here. That is what keeps
   * the fiş from declaring a rate nobody chose: the server reads this only in the feed's silence and
   * stamps whatever it finds `Entered`.</p>
   *
   * <p>The rate box's own value, so a typed 0 lands here too — and a zero is no rate. The command
   * declares what `declaredRate` makes of this, never the signal itself.</p>
   */
  protected readonly enteredPureGoldRate = signal<number | null>(null);

  /**
   * The has altın rate this fiş will be sealed at — the one in force, or the one somebody typed — as
   * `PureGoldRate` reports it. Read-only here: it previews a residual in grams and gates the submit,
   * and it is never what the command declares; that is {@link enteredPureGoldRate} alone.
   */
  protected readonly goldRateInForce = signal<number | null>(null);

  /** Whether the fiş has a has altın rate to be sealed at. */
  protected readonly rateSatisfied = computed(() => this.goldRateInForce() !== null);

  /**
   * The rate lock {@link goldRateInForce} was read on, as `PureGoldRate` reports it — null for one
   * read on no lock, and `undefined` while it has read nothing yet, which is how the till opens.
   * The read-out keeps its figure on screen while the basket's new lock is asked for its own, so
   * for that moment this is not the lock the basket holds.
   */
  protected readonly goldRateReadOn = signal<string | null | undefined>(undefined);

  /**
   * The rate control itself, so a refusal can send it back to the feed.
   *
   * <p>Unconditional in the template, so this is never empty in practice — read through `?.` anyway
   * rather than asserted, because a `viewChild` that a future edit puts behind an `@if` would
   * otherwise throw inside a `catch`, turning a refusal the seller can fix into a screen that
   * stops.</p>
   */
  private readonly rateControl = viewChild(PureGoldRate);

  /**
   * A fiş cannot be sealed without a rate, and a residual cannot be carried in metal nothing can
   * price — disabling the button here is not closing the sale, it is asking for the one figure still
   * missing before the drawer can be trusted.
   *
   * <p><b>And not at a rate other than the one on screen.</b> While the basket's lock is on its
   * way, and until the read-out has read its figure on the lock the basket holds, the button
   * waits — greyed, with no sentence: it is a round trip or two, and nothing for the seller to
   * fix. The rule is the basket's (`SaleDraft.sealsAtRateReadOn`).</p>
   */
  protected readonly canComplete = computed(
    () =>
      this.rateSatisfied() &&
      this.draft.sealsAtRateReadOn(this.goldRateReadOn()) &&
      !this.residualUnpriceable() &&
      !this.entryPending() &&
      // The rate first: a lapsed lock, a renewal in flight and a question — answerable or void —
      // each put their own control where the button is, and none of them is a fiş that may be
      // sealed. One rule, and it is the renewal's own.
      this.renewal.readyToSeal() &&
      this.draft.canComplete(),
  );

  /**
   * The valuables the basket both gives and takes, named — or null while there are none.
   *
   * <p>Named rather than counted, because "one valuable is on both sides" leaves the seller hunting
   * a basket they have to re-read. `SaleDraft.givenAndTaken` says why the pair is refused at all.</p>
   */
  protected readonly givenAndTaken = computed(() => {
    const clashing = this.draft.givenAndTaken();

    return clashing.length === 0
      ? null
      : clashing.map((asset) => this.namer.label(asset)).join(', ');
  });

  /**
   * The losing lines the server named, each paired with the basket row it points at — or null while
   * there is nothing to ask.
   *
   * <p>The name comes off the row the seller is already looking at, which is why the server sends an
   * index and no label: `toItemRows` and `toTenderRows` name a line through `ValuableNamer` and the
   * i18n catalogue, in the seller's own language, and a second namer on the server would drift from
   * this one the first time a coin was renamed.</p>
   *
   * <p>A row that cannot be found falls back to the fiş's own word for its side rather than being
   * dropped: the figures are the point, and a line silently missing from the table would understate
   * what the owner is agreeing to.</p>
   */
  protected readonly belowCost = signal<BelowCostLine[] | null>(null);

  /** Closing the dialog any of its four ways is a refusal to sell at a loss. Nothing else to undo. */
  protected onBelowCostVisible(visible: boolean): void {
    if (!visible) this.belowCost.set(null);
  }

  private namedLosses(losses: readonly BelowCostLoss[]): BelowCostLine[] {
    return losses.map((loss) => {
      const rows = loss.side === 'Item' ? this.itemRows() : this.tenderRows();
      const row = rows[loss.index];

      return {
        ...loss,
        label: row
          ? [row.label, row.sublabel].filter(Boolean).join(' · ')
          : this.t(loss.side === 'Item' ? 'sale.itemsBasket' : 'sale.tendersBasket'),
      };
    });
  }

  /**
   * Sends the fiş, and asks once if the shop would be trading at a loss.
   *
   * <p><b>Asked after the refusal, not before it.</b> Whether a line is under cost is a question only
   * the server can answer — the basket holds prices and quantities, and the cost is deliberately not
   * on the wire even for an owner's POS. So the first attempt goes out plainly, and the one error
   * code that means "the shop can still choose this" turns into a question rather than a dead end.
   * Staff never see it: the latitude refuses them first, with a different code and no way past.</p>
   *
   * <p><b>Sealed on the basket's own rate lock, or not at all.</b> One that has lapsed is never
   * replaced here — `SaleDraft.lockForSealing` — because a fresh one would seal prices nobody read
   * on it. The basket stays as it is, the screen says "Kur eskidi", and a renewal is the way
   * through.</p>
   */
  protected async complete(acceptLoss = false): Promise<void> {
    // A loss the owner is still being asked about was worked out at a rate that has since lapsed.
    // The question goes with the rate: left open, its confirm would be a button that does nothing.
    if (this.draft.rateStale()) this.belowCost.set(null);

    if (!this.canComplete() || this.isCompleting()) return;

    this.isCompleting.set(true);

    // Outside the `try`: the `catch` has to know which lock the server refused.
    let rateLockId: string | null = null;

    // A plain await, not a resource: a resource aborts its in-flight load when its injection context
    // dies, so navigating away mid-save would cancel the write with the server state unknown. That
    // holds from the moment the lock is in hand. A till left while the lock is still being opened
    // sends nothing at all — the holder is ended with its screen and never answers
    // (`RateLockHolder.end`) — so there is no write to be unsure of.
    try {
      // The basket's own lock — the snapshot every price in it was read from — so the fiş is sealed
      // at the rate its prices were told at. A lapsed one is not replaced here: that rejects, the
      // `catch` below sees a lapse, and the screen is already saying "Kur eskidi". Inside the `try`,
      // so an open that fails leaves the basket as it was and the button usable again.
      rateLockId = await this.draft.lockForSealing();

      // What the figure in the rate box declares — nothing, for an empty box or a typed 0.
      const enteredRate = declaredRate(this.enteredPureGoldRate());

      const command: CompleteSaleDocumentCommand = {
        vaultId: this.draft.vaultId()!,
        counterpartyId: this.draft.customer()?.id ?? null,
        currency: this.draft.currency(),
        // Null keeps the debt in money, and is what a paid-up fiş sends whatever the toggle last said.
        // The metal is the fiş's own; whether to carry the debt in it is asked, never inferred: a fiş
        // full of gold may still be settled in lira, and guessing would decide the price risk.
        currentAccountUnit: this.draft.currentAccountUnit(),
        occurredAt: null,
        notes: this.draft.notes() || null,
        // The labels are ours, for the basket rows; the wire carries only what the backend asked for.
        items: this.draft.items().map(toItemInput),
        tenders: this.draft.tenders().map(toTenderInput),
        acceptLoss,
        // One currency, one entry — the document has exactly one, so the list the backend accepts
        // (built to disambiguate across several) never holds more than the document's own rate. Null
        // whenever nobody typed one, which is what tells the server the feed was speaking.
        enteredPureGoldRates:
          enteredRate === null ? null : [{ currency: this.draft.currency(), rate: enteredRate }],
        // An id, never a rate: the figures are the server's own copy.
        rateLockId,
      };

      const id = await lastValueFrom(this.salesApi.completeSale(command));

      this.belowCost.set(null);
      this.toast.success(this.t('sale.completed'));
      this.draft.reset();
      await this.router.navigate(['/sales', id]);
    } catch (error) {
      // The interceptor has already shown what went wrong — not enough in the drawer, a piece
      // already sold, another seller ahead of us. All three leave the basket exactly as it was, so
      // the seller can fix one line rather than start over.
      this.isCompleting.set(false);

      // The basket's lock ran out — on this device's clock, found as the fiş was about to go, or on
      // the server, which restarted or whose ten minutes ended while this was on its way. No fiş was
      // written. A lock the server refused is marked lapsed here, so it is not sent again; one this
      // side found lapsed has marked itself. Either way the screen now says "Kur eskidi", and a loss
      // the owner was being asked about goes with the rate it was worked out at.
      if (recordLapse(this.draft.rateLock, rateLockId, error)) {
        this.belowCost.set(null);
        return;
      }

      // The two kinds of refusal this screen can do something about, and they are mutually exclusive.
      //
      // A rate refusal means the feed went quiet after this screen was drawn, so the read-out is
      // still showing a figure the server will no longer seal at. Both halves are sent back to it:
      // the control, which opens the input the counter types in, and the residual preview, so the
      // gram figure the seller reads out loud cannot outlive the rate it was worked out from. This
      // is the whole recovery — no clock re-asks either of them, because a refused fiş leaves the
      // basket exactly as it was and the tap is the only moment the answer matters.
      //
      // Asked of `isRateRefusal` rather than against codes named here, because which codes mean
      // this belongs to the control that lifts them.
      const code = codeOf(error);
      const losses = belowCostLosses(error);

      if (isRateRefusal(code)) {
        this.rateControl()?.refresh();
        this.silverRate.reload();
      } else if (losses !== null && !acceptLoss) {
        this.belowCost.set(this.namedLosses(losses));
      }

      return;
    }

    this.isCompleting.set(false);
  }
}

/** The document's own error code, when the failure carried one. */
function codeOf(error: unknown): string | undefined {
  return (error as HttpErrorResponse | undefined)?.error?.code;
}

/**
 * A scanned product as the basket line it becomes, before the fiş has a price for it — the price is
 * the basket's to decide, see `SaleDraft.enterPiece`.
 */
function pieceOf(product: ProductDto): ScannedPiece {
  return {
    productId: product.id,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    // A barcoded piece is one piece: its own price is the line, so there is no lot to price.
    basis: 'PerUnit',
    productKind: kindOfProduct(product.pricingMode, product.metalType),
    description: null,
    label: product.productName ? `${product.code} · ${product.productName}` : product.code,
  };
}

/**
 * The two drafts, reduced to exactly the shapes the command declares.
 *
 * <p><b>Built field by field rather than by stripping the extras off a copy.</b> One generic helper
 * used to `delete` a `label` and hand back `Omit<T, 'label'>`, which was the whole shape only while
 * `label` was the only thing a draft added. `bankAccountLabel` arrived later and rode along on every
 * card and havale line — an undeclared member of a POST body, invisible in the wild because
 * `System.Text.Json` ignores members it does not recognise.</p>
 *
 * <p>Naming the fields hands the guarantee to the compiler, in both directions: every member of
 * `SaleItemInput` and `SaleTenderInput` is required, so dropping one fails the return type, and the
 * excess-property check on a fresh object literal rejects anything the contract does not declare. A
 * field added to either draft can no longer reach the wire by default — which is exactly how
 * `bankAccountLabel` got there.</p>
 */
function toItemInput(item: DraftItem): SaleItemInput {
  return {
    productId: item.productId,
    kind: item.kind,
    currency: item.currency,
    purity: item.purity,
    goldCoinId: item.goldCoinId,
    quantity: item.quantity,
    basis: item.basis,
    price: item.price,
    description: item.description,
  };
}

function toTenderInput(tender: DraftTender): SaleTenderInput {
  return {
    tenderKind: tender.tenderKind,
    currency: tender.currency,
    purity: tender.purity,
    goldCoinId: tender.goldCoinId,
    quantity: tender.quantity,
    basis: tender.basis,
    price: tender.price,
    // Straight through: DraftTender extends SaleTenderInput, so the basket already carries the
    // card grouped exactly as the wire wants it. TenderDialog is where the three become one or none.
    card: tender.card,
    settlementVaultId: tender.settlementVaultId,
    description: tender.description,
  };
}
