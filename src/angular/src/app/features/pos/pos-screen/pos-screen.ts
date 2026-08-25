import { DecimalPipe } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { lastValueFrom } from 'rxjs';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import { CustomersService } from '@core/api/customers/customers.service';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { suppressErrors } from '@core/interceptors';
import type {
  CompleteSaleDocumentCommand,
  SettlementUnit,
  CustomerOptionDto,
  TenderKind,
  ValuableKind,
  VaultSummaryDto,
} from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { PhonePipe } from '@shared/phone';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import {
  balanceToneClass,
  exceedsCreditLimit,
  formatGrams,
  formatMoney,
  isMetalUnit,
  SettlementPipe,
} from '@shared/money';
import {
  GIVEN_VALUABLE_KINDS,
  GoldCoinCatalog,
  isPricedAtPar,
  kindIcon,
  kindTone,
  ValuableNamer,
} from '@shared/valuables/valuable';
import { VaultContentsDrawer } from '../shared/vault-contents-drawer/vault-contents-drawer';
import { kindsInStock, vaultStock } from '../shared/vault-stock';
import { FormsModule } from '@angular/forms';
import { SessionStore } from '@core/state/session.store';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { ItemDialog } from '../item-dialog/item-dialog';
import { KindButtons, type KindButton } from '../shared/kind-buttons/kind-buttons';
import { TenderDialog } from '../tender-dialog/tender-dialog';
import { BasketLines, type BasketRow } from '@features/pos/shared/basket-lines/basket-lines';
import {
  fineGramsOf,
  isPaymentRail,
  itemAsset,
  kindLabelKey,
  lineTotal,
  SaleDraft,
  TENDER_ORDER,
  tenderAsset,
  tenderIcon,
  tenderTone,
  tenderValuableKind,
  type DraftItem,
  type DraftTender,
} from '../shared/sale-draft';

/** Which basket the phone is showing. On a desk both are on screen and this only drives the chips. */
type Basket = 'items' | 'tenders';

/**
 * ⭐ The counter screen — the one the whole phase is for.
 *
 * <p>Two baskets: what the customer is taking away, and what they are handing over. A jeweler runs
 * both at once — "100.000'lik seti aldı, 30.000'lik hurda verdi, 50.000 nakit verdi" — and the number
 * between them is the sale. That number lives in a bar pinned to the bottom of the viewport, because
 * it is what the seller looks at while their other hand is on the scale.</p>
 *
 * <p><b>Tabs on a phone, side by side on a desk.</b> Not a table either way: a basket line is a name,
 * a quantity in its own unit and a total, and three of those are not columns worth sorting.</p>
 *
 * <p>Nothing reaches the server until "fişi tamamla". The basket is on the phone, which is why the
 * backend has no draft status — a closed tab loses a basket rather than leaving a drawer movement
 * that nobody can explain.</p>
 */
@Component({
  selector: 'app-pos-screen',
  imports: [
    BasketLines,
    ButtonDirective,
    DecimalPipe,
    EmptyState,
    FloatLabel,
    FormsModule,
    InputText,
    ItemDialog,
    KindButtons,
    LoadError,
    PageHeader,
    PhonePipe,
    RouterLink,
    Select,
    SelectButton,
    SettlementPipe,
    Skeleton,
    TenderDialog,
    VaultContentsDrawer,
  ],
  templateUrl: './pos-screen.html',
})
export class PosScreen {
  private readonly vaultsApi = inject(VaultsService);
  private readonly productsApi = inject(ProductsService);
  private readonly customersApi = inject(CustomersService);
  private readonly currentAccountsApi = inject(CurrentAccountsService);
  private readonly salesApi = inject(SalesService);
  private readonly exchangeRates = inject(ExchangeRatesService);
  private readonly toast = inject(ToastHelper);
  private readonly router = inject(Router);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // The catalog has to be in flight before the first coin line paints, or it renders as "unknown".
  // Not read here directly — `namer` is what reads it.
  private readonly catalog = inject(GoldCoinCatalog);

  // Names every basket row's quantity in the unit that row is counted in. The one place that knows
  // whether "100" means pieces, grams or dollars.
  private readonly namer = inject(ValuableNamer);

  /**
   * The basket, denominated in the shop's own money.
   *
   * <p>`preferredCurrency` is passed in rather than defaulted inside {@link SaleDraft}, which is what
   * it used to be: a `signal('TRY')` nothing ever wrote to. Every fiş a USD or EUR shop completed was
   * therefore written to the ledger as lira — `CompleteSaleDocumentCommand.currency` is read straight
   * off this — while the summary screen printed those same figures under a dollar sign.</p>
   */
  protected readonly draft = new SaleDraft(inject(LookupData).preferredCurrency);

  protected readonly basket = signal<Basket>('items');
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
   * <p><b>Four buttons, not six.</b> {@link GIVEN_VALUABLE_KINDS} drops the two hurdas: a shop takes
   * scrap in and never hands it back, so those buttons were a tap that could only end in a dialog
   * nobody wanted. The taking grid still carries both, which is the one place the two grids
   * deliberately differ — everything the drawer gives, it can also take.</p>
   *
   * <p>The coarsest of the three gates, and the first one a seller meets: a kind is closed off only
   * when every row under it is empty, because pressing it would otherwise open a dialog whose every
   * answer is "kasada yok". {@link ValuablePicker} takes it from there per coin and per karat, and the
   * quantity field per line.</p>
   */
  protected readonly itemButtons = computed<KindButton<ValuableKind>[]>(() => {
    const stocked = kindsInStock(this.activeVault(), this.draft.items());

    return this.sortByLabel(
      GIVEN_VALUABLE_KINDS.map((value) => ({
        ...this.toButton(value, `${kindIcon(value)} ${kindTone(value)}`),
        disabled: !stocked.has(value),
      })),
    );
  });

  /**
   * The eight tender buttons: substances A–Z, then the two rails.
   *
   * <p><b>Substances first, then the rails.</b> Kart and Havale are appended rather than sorted in
   * among the metals, so the row a seller reaches for over-the-counter value stays contiguous and the
   * kinds this grid shares with the giving one keep the same relative order in both.</p>
   *
   * <p>Collated here rather than reordering {@link TENDER_ORDER}, because "alphabetical" is a
   * different order in each of the three languages — "Nakit" sits sixth in Turkish and "Cash" first
   * in English. A static array can only be alphabetical in one of them; collating the translated
   * strings is alphabetical in whichever is on screen.</p>
   *
   * <p><code>localeCompare</code> with the app's locale, not a bare <code>&lt;</code>: Turkish orders
   * ç, ğ, ı, ö, ş, ü after their bare forms rather than after z, so codepoint order would put "Çeyrek"
   * past every unaccented word.</p>
   */
  protected readonly tenderButtons = computed<KindButton<TenderKind>[]>(() => {
    const buttons = TENDER_ORDER.map((value) =>
      this.toButton(value, `${tenderIcon(value)} ${tenderTone(value)}`),
    );

    return [
      ...this.sortByLabel(buttons.filter((b) => !isPaymentRail(b.value))),
      ...this.sortByLabel(buttons.filter((b) => isPaymentRail(b.value))),
    ];
  });

  private toButton<T extends ValuableKind | TenderKind>(value: T, icon: string): KindButton<T> {
    return { value, label: this.t(kindLabelKey(value)), icon };
  }

  private sortByLabel<T extends string>(buttons: KindButton<T>[]): KindButton<T>[] {
    const collator = new Intl.Collator(this.locale);

    return buttons.sort((a, b) => collator.compare(a.label, b.label));
  }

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
  protected readonly stock = computed(() => vaultStock(this.activeVault(), this.draft.items()));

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

  constructor() {
    // A seller with one drawer should never have to pick it. With several, the first is a starting
    // point they can change — better than an empty select that blocks the CTA with no explanation.
    effect(() => {
      const vaults = this.vaults();
      if (vaults.length === 0) return;

      untracked(() => {
        if (this.draft.vaultId() === null) this.draft.vaultId.set(vaults[0].id);
      });
    });
  }

  // ── Barcode ──────────────────────────────────────────────────────────
  protected readonly barcode = signal('');
  protected readonly isScanning = signal(false);

  /**
   * Looks a product up by its code and drops it straight in the basket.
   *
   * No dialog: a jeweler scans, and a confirmation step between the scanner and the basket is two
   * taps per piece with a customer waiting. The price arrives from the product's own pricing and can
   * be edited on the line.
   */
  protected async addByCode(): Promise<void> {
    const code = this.barcode().trim();
    if (!code || this.isScanning()) return;

    this.isScanning.set(true);

    try {
      const page = await lastValueFrom(
        this.productsApi.getProducts({ ProductCode: code, PageNumber: 1, PageSize: 1 }),
      );

      const product = page.items?.[0];

      if (!product) {
        this.toast.warn(this.t('sale.productNotFound', { code }));
        return;
      }

      // A Product row is one physical piece, so a second line is the same ring sold twice. The
      // backend refuses it too; catching it here saves the seller a round trip.
      if (this.draft.hasProduct(product.id)) {
        this.toast.warn(this.t('sale.productAlreadyAdded', { code: product.code }));
        return;
      }

      this.draft.addItem({
        productId: product.id,
        kind: null,
        currency: null,
        purity: null,
        goldCoinId: null,
        quantity: 1,
        unitPrice: product.price,
        description: null,
        label: product.productName ? `${product.code} · ${product.productName}` : product.code,
      });

      this.barcode.set('');
    } catch {
      this.toast.error(this.t('sale.productLookupFailed'));
    } finally {
      this.isScanning.set(false);
    }
  }

  // ── Customer ─────────────────────────────────────────────────────────
  protected readonly customerTerm = signal('');

  private readonly customerResource = rxResource({
    // Two characters before the first request: a single letter matches most of the book and is a
    // query nobody wanted.
    params: () =>
      this.customerTerm().trim().length >= 2
        ? { Term: this.customerTerm().trim(), Limit: 8 }
        : undefined,
    stream: ({ params }) => this.customersApi.searchCustomers(params),
  });

  // hasValue() for the same reason as `vaults` — a failed search must leave the seller with an empty
  // suggestion list, not a frozen counter.
  protected readonly customerMatches = computed<CustomerOptionDto[]>(() =>
    this.customerResource.hasValue() ? this.customerResource.value() : [],
  );

  protected pickCustomer(customer: CustomerOptionDto): void {
    this.draft.customerId.set(customer.id);
    this.draft.customerName.set(customer.fullName);
    this.customerTerm.set('');
  }

  protected clearCustomer(): void {
    this.draft.customerId.set(null);
    this.draft.customerName.set(null);
  }

  /**
   * The picked customer's limit and open balances — asked the moment a name goes on the fiş, so the
   * answer is on screen before the residual is agreed out loud. Not suppressed: this fetch has no
   * inline error state, so the toast is its only report, and {@link creditWarning} simply stays
   * silent.
   */
  private readonly creditStanding = rxResource({
    params: () => {
      const id = this.draft.customerId();

      return id === null ? undefined : { id };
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
      prospective: this.settlementLabel(prospective, unit),
      limit: this.settlementLabel(creditLimit, unit),
    };
  });

  /** The same spelling `SettlementPipe` prints — the warning must read like the figures around it. */
  private settlementLabel(value: number, unit: SettlementUnit): string {
    return isMetalUnit(unit)
      ? `${formatGrams(value, this.locale)} gr`
      : formatMoney(value, this.locale, unit);
  }

  /**
   * The fine-gram rate, fetched only while the seller is carrying the residual in metal.
   *
   * <p><b>The same endpoint the completing handler converts at</b> — both reach
   * `IExchangeRateService.GetMetalGramRateAsync`, so the grams the seller reads out loud and the
   * grams written to the ledger cannot come off two different instruments. This used to ask for a
   * 24K <i>bar</i> quote and divide by that: a bar is a manufactured product priced apart from has,
   * so a 100.000 TL residual previewed at 13,981 g and recorded at 14,069 g.</p>
   *
   * <p>Still a preview — the handler re-fetches at the moment of completion, because a rate the
   * client sent would be a record of what the shop was told it was quoted, not what the market
   * said. Only the instrument is now guaranteed to match; the rate may still have moved.</p>
   */
  private readonly gramRate = rxResource({
    params: () => {
      const unit = this.draft.currentAccountUnit();

      return unit === null ? undefined : { Unit: unit, Currency: this.draft.currency() };
    },
    stream: ({ params }) => this.exchangeRates.getMetalGramRate(params),
  });

  /**
   * What the residual comes to in grams, or null while there is no rate or no metal chosen.
   *
   * The number the seller is actually agreeing out loud — "kalan 4,58 gram" — so it has to be on the
   * screen before they tap, not on the fiş afterwards.
   */
  protected readonly residualInGrams = computed(() => {
    if (this.draft.currentAccountUnit() === null) return null;

    const rate = this.gramRate.hasValue() ? this.gramRate.value().gramRate : null;

    return rate && rate > 0 ? fineGramsOf(this.draft.currentAccountAmount(), rate) : null;
  });

  /**
   * What the residual may be carried in: the document's own money, or grams of fine gold.
   *
   * Offered only while there is a residual — a settled fiş carries nothing, and a register chosen
   * against nothing is a decision the backend refuses anyway.
   */
  protected readonly residualUnitOptions = computed(() => [
    { value: null, label: this.t(`settlementUnit.${this.draft.currency()}`) },
    { value: 'PureGoldGram' as SettlementUnit, label: this.t('settlementUnit.PureGoldGram') },
  ]);

  /**
   * True when the basket does not settle and nobody's name is on it.
   *
   * The one refusal a seller meets often, so it is shown as a hint under the total rather than as a
   * toast after the tap — veresiye with nobody's name on it is a debt the shop cannot collect.
   */
  protected readonly needsCustomer = computed(
    () => !this.draft.isSettled() && this.draft.customerId() === null,
  );

  // ── Line dialogs ─────────────────────────────────────────────────────
  protected readonly itemDialogVisible = signal(false);
  protected readonly tenderDialogVisible = signal(false);
  protected readonly activeItemKind = signal<ValuableKind>('GoldCoin');
  protected readonly activeTenderKind = signal<TenderKind>('Cash');

  protected openItem(kind: ValuableKind): void {
    this.activeItemKind.set(kind);
    this.itemDialogVisible.set(true);
  }

  protected openTender(kind: TenderKind): void {
    this.activeTenderKind.set(kind);
    this.tenderDialogVisible.set(true);
  }

  protected onItemAdded(item: DraftItem): void {
    this.draft.addItem(item);
  }

  protected onTenderAdded(tender: DraftTender): void {
    this.draft.addTender(tender);
  }

  /**
   * The two baskets, with every decision already made.
   *
   * <p>The template renders these and decides nothing. It used to call four methods per row — what
   * the quantity is counted in, whether a rate is worth printing, twice over for the two baskets —
   * and every one of them ran again on every change detection, for figures that only move when a
   * line is added or dropped. Naming a valuable is not free either: it reaches the coin catalog.</p>
   *
   * <p>It is also the shape {@link SaleDetail} already uses for the same rows on the fiş it produces,
   * so the counter and the receipt now decide these three things in one way rather than two.</p>
   */
  protected readonly itemRows = computed<BasketRow[]>(() =>
    this.draft.items().map((line, index) => {
      const asset = itemAsset(line);

      return {
        index,
        label: line.label,
        sublabel: null,
        // Barcoded stock is one physical piece — which is why `lineTotal` ignores its quantity.
        quantity: asset === null ? '1' : this.namer.quantity(asset, line.quantity),
        rate: this.rateOf(line, asset?.kind ?? null, line.currency),
        total: this.money(lineTotal(line)),
        instalments: null,
      };
    }),
  );

  protected readonly tenderRows = computed<BasketRow[]>(() =>
    this.draft.tenders().map((line, index) => ({
      index,
      // The instrument, then the substance under it: "Kart · Türk Lirası".
      label: this.t(`sale.tenderKind.${line.tenderKind}`),
      sublabel: line.label,
      quantity: this.namer.quantity(tenderAsset(line), line.quantity),
      rate: this.rateOf(line, tenderValuableKind(line.tenderKind), line.currency),
      total: this.money(lineTotal(line)),
      instalments: line.instalments && line.instalments > 1 ? line.instalments : null,
    })),
  );

  /**
   * The rate beside a quantity, or null when there is none worth printing.
   *
   * A lira against a lira is 1, every time — see {@link isPricedAtPar}. "1.000,00 ₺ × 1,00 ₺" is the
   * same figure twice with a multiplication sign between them, and it is the commonest row there is.
   */
  private rateOf(
    line: { unitPrice: number },
    kind: ValuableKind | null,
    currency: SettlementUnit | null,
  ): string | null {
    if (kind !== null && isPricedAtPar(kind, currency, this.draft.currency())) return null;

    return this.money(line.unitPrice);
  }

  /** The document's money — the same rule the `settlement` pipe renders the totals with. */
  private money(value: number): string {
    return formatMoney(value, this.locale, this.draft.currency());
  }

  /**
   * The colour a customer's standing balance is drawn in — the same rule the cari screens use.
   *
   * Positive means they owe us. This search list painted every balance red, including the ones where
   * the shop is the one that owes, which is the direction a seller least wants to misread while
   * picking a name.
   */
  protected readonly balanceTone = balanceToneClass;

  // ── Completing ───────────────────────────────────────────────────────
  protected readonly isCompleting = signal(false);

  protected async complete(): Promise<void> {
    if (!this.draft.canComplete() || this.isCompleting()) return;

    this.isCompleting.set(true);

    // A plain await, not a resource: a resource aborts its in-flight load when its injection context
    // dies, so navigating away mid-save would cancel the write with the server state unknown.
    try {
      const command: CompleteSaleDocumentCommand = {
        vaultId: this.draft.vaultId()!,
        customerId: this.draft.customerId(),
        currency: this.draft.currency(),
        // Null keeps the debt in money. Sent as chosen, never inferred from the basket: a fiş full of
        // gold may still be settled in lira, and guessing would decide the price risk for the shop.
        currentAccountUnit: this.draft.currentAccountUnit(),
        occurredAt: null,
        notes: this.draft.notes() || null,
        // The label is ours, for the basket rows; the wire carries only what the backend asked for.
        items: this.draft.items().map(stripLabel),
        tenders: this.draft.tenders().map(stripLabel),
      };

      const id = await lastValueFrom(this.salesApi.completeSale(command));

      this.toast.success(this.t('sale.completed'));
      this.draft.reset();
      await this.router.navigate(['/sales', id]);
    } catch {
      // The interceptor has already shown what went wrong — not enough in the drawer, a piece
      // already sold, another seller ahead of us. All three leave the basket exactly as it was, so
      // the seller can fix one line rather than start over.
      this.isCompleting.set(false);
      return;
    }

    this.isCompleting.set(false);
  }
}

/** Drops the screen-only display label, leaving exactly the shape the command declares. */
function stripLabel<T extends { label: string }>(line: T): Omit<T, 'label'> {
  const copy = { ...line };
  delete (copy as Partial<T>).label;

  return copy;
}
