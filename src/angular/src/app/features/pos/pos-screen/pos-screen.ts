import { DecimalPipe } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { lastValueFrom } from 'rxjs';
import { CustomersService } from '@core/api/customers/customers.service';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type {
  CompleteSaleDocumentCommand,
  SettlementUnit,
  CustomerOptionDto,
  TenderKind,
  VaultSummaryDto,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import { ToastHelper } from '@core/ui';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { FormsModule } from '@angular/forms';
import { SessionStore } from '@core/state/session.store';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { ItemDialog } from '../item-dialog/item-dialog';
import { TenderDialog } from '../tender-dialog/tender-dialog';
import {
  SaleDraft,
  TENDER_ORDER,
  tenderIcon,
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
    DecimalPipe,
    FormsModule,
    RouterLink,
    ButtonDirective,
    FloatLabel,
    InputText,
    Select,
    SelectButton,
    Skeleton,
    EmptyState,
    LoadError,
    PageHeader,
    ItemDialog,
    TenderDialog,
  ],
  templateUrl: './pos-screen.html',
})
export class PosScreen {
  private readonly vaultsApi = inject(VaultsService);
  private readonly productsApi = inject(ProductsService);
  private readonly customersApi = inject(CustomersService);
  private readonly salesApi = inject(SalesService);
  private readonly valuations = inject(ValuationsService);
  private readonly toast = inject(ToastHelper);
  private readonly router = inject(Router);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // Injected but not read here: every basket line names its valuable through ValuableNamer, and the
  // catalog has to be in flight before the first coin line paints or it renders as "unknown".
  private readonly catalog = inject(GoldCoinCatalog);

  protected readonly draft = new SaleDraft();

  protected readonly basket = signal<Basket>('items');
  protected readonly tenderIcon = tenderIcon;

  /**
   * Whether to offer the "create a drawer" way out.
   *
   * `isTenantAdmin`, not `isAnyAdmin`: `/my-vault/manage` sits behind `adminGuard`, which reads
   * exactly this role. A SuperAdmin would see the button and be bounced to `/home` — the button has
   * to mean what the guard means or it is a dead end.
   */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  /**
   * The seven tender buttons, A–Z by the label the seller is actually reading.
   *
   * <p>Sorted here rather than reordering {@link TENDER_ORDER}, because "alphabetical" is a different
   * order in each of the three languages — "Nakit" sits sixth in Turkish and "Cash" first in English.
   * A static array can only be alphabetical in one of them; collating the translated strings is
   * alphabetical in whichever is on screen.</p>
   *
   * <p><code>localeCompare</code> with the app's locale, not a bare <code>&lt;</code>: Turkish orders
   * ç, ğ, ı, ö, ş, ü after their bare forms rather than after z, so codepoint order would put "Çeyrek"
   * past every unaccented word.</p>
   */
  protected readonly tenderOrder = computed(() => {
    const collator = new Intl.Collator(this.locale);
    return [...TENDER_ORDER].sort((a, b) =>
      collator.compare(this.t('sale.tenderKind.' + a), this.t('sale.tenderKind.' + b)),
    );
  });

  // ── The drawer everything moves through ──────────────────────────────
  private readonly vaultsResource = rxResource({
    params: () => ({}),
    stream: () => this.vaultsApi.getMyVaults(),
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
   * True when the basket does not settle and nobody's name is on it.
   *
   * The one refusal a seller meets often, so it is shown as a hint under the total rather than as a
   * toast after the tap — veresiye with nobody's name on it is a debt the shop cannot collect.
   */
  /**
   * What the residual may be carried in: the document's own money, or grams of fine gold.
   *
   * Offered only while there is a residual — a settled fiş carries nothing, and a register chosen
   * against nothing is a decision the backend refuses anyway.
   */
  /**
   * The fine-gram rate, fetched only while the seller is carrying the residual in metal.
   *
   * <p>Priced through the same door every line uses, so the gram figure on screen and the one the
   * backend converts at come from one rate feed rather than two. It is still a preview: the handler
   * fetches its own rate at the moment of completion, because a rate the client sent would be a
   * record of what the shop was told it was quoted.</p>
   */
  private readonly gramRate = rxResource({
    params: () =>
      this.draft.currentAccountUnit() === null ? undefined : { currency: this.draft.currency() },
    stream: ({ params }) =>
      this.valuations.valueValuable({
        Kind: 'GoldBar',
        Purity: toKaratQueryValue('24K'),
        Quantity: 1,
        Side: 'Sell',
        QuoteIn: params.currency,
      }),
  });

  /**
   * What the residual comes to in grams, or null while there is no rate or no metal chosen.
   *
   * The number the seller is actually agreeing out loud — "kalan 4,58 gram" — so it has to be on the
   * screen before they tap, not on the fiş afterwards.
   */
  protected readonly residualInGrams = computed(() => {
    if (this.draft.currentAccountUnit() === null) return null;

    const rate = this.gramRate.hasValue() ? this.gramRate.value().rateUsed : null;

    return rate && rate > 0 ? this.draft.currentAccountAmount() / rate : null;
  });

  protected readonly residualUnitOptions = computed(() => [
    { value: null, label: this.t(`settlementUnit.${this.draft.currency()}`) },
    { value: 'PureGoldGram' as SettlementUnit, label: this.t('settlementUnit.PureGoldGram') },
  ]);

  protected readonly needsCustomer = computed(
    () => !this.draft.isSettled() && this.draft.customerId() === null,
  );

  // ── Line dialogs ─────────────────────────────────────────────────────
  protected readonly itemDialogVisible = signal(false);
  protected readonly tenderDialogVisible = signal(false);
  protected readonly activeTenderKind = signal<TenderKind>('Cash');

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

  /** A product line is one piece; everything else multiplies out. Mirrors the backend exactly. */
  protected lineTotal(line: {
    productId?: number | null;
    quantity: number;
    unitPrice: number;
  }): number {
    return (
      Math.round((line.productId != null ? line.unitPrice : line.unitPrice * line.quantity) * 100) /
      100
    );
  }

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
