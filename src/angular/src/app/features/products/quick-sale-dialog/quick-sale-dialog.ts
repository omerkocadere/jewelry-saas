import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { lastValueFrom } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { form, max, min, type FieldTree, type TreeValidationResult } from '@angular/forms/signals';
import type {
  CompleteSaleDocumentCommand,
  CustomerOptionDto,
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
import { CustomerPicker } from '@shared/customers/customer-picker/customer-picker';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { BelowCostDialog, belowCostLosses, type BelowCostLine } from '@shared/pricing';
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

/**
 * Sells one piece for cash without leaving the product screen — a real fiş, the same
 * `CompleteSaleDocumentCommand` the till sends, with one product line and one cash tender.
 *
 * <p><b>Cash in the shop's own money, and nothing else.</b> A card needs a terminal and its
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
    CustomerPicker,
    FloatLabel,
    FormsModule,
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

  /** The document's money. Product prices already arrive in it, so there is nothing to convert. */
  protected readonly currency = inject(LookupData).preferredCurrency;

  // ── Drawer ───────────────────────────────────────────────────────────
  /**
   * Fetched only while open. Not suppressed: the dialog has no inline error panel for it, so the
   * toast is its report and the sell button simply stays disabled.
   */
  private readonly vaultsResource = rxResource({
    params: () => (this.visible() ? {} : undefined),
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
   * drawer already chosen. `linkedSignal` so a hand pick holds until the list itself changes.
   */
  protected readonly vaultId = linkedSignal<number | null>(() =>
    defaultDrawerId(this.storeDrawers(), this.rememberedDrawer.id()),
  );

  /** A drawer picked by hand is also this counter's drawer next time — the till remembers it too. */
  protected chooseDrawer(vaultId: number | null): void {
    this.vaultId.set(vaultId);
    this.rememberedDrawer.remember(vaultId);
  }

  // ── Customer ─────────────────────────────────────────────────────────
  /** Optional: a paid-up fiş needs no name, but one given puts the sale in that customer's history. */
  protected readonly customer = linkedSignal<boolean, CustomerOptionDto | null>({
    source: this.visible,
    computation: () => null,
  });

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
      requiredWhenTouched(path.salePrice);
      min(path.salePrice, 0.01);
      max(path.salePrice, MAX_MONEY_AMOUNT);
    },
    {
      submission: {
        action: (field) => this.send(field),
      },
    },
  );

  /** True while the live price is being fetched — the button spins and cannot be pressed twice. */
  protected readonly fetchingPrice = signal(false);

  /**
   * Fills in the list price as the server prices it right now.
   *
   * <p><b>Fetched on the tap, not taken from the page.</b> The price the product screen loaded with
   * was worked out from the rate at that moment, and a screen left open at the counter goes on showing
   * it while gold moves. A button called "anlık" has to mean now: the server prices the piece on every
   * read from its current rates, so asking again is what makes the figure live.</p>
   *
   * <p>Not suppressed: the dialog has no inline state for a failed read, so the interceptor's toast is
   * the report and the box keeps whatever it held.</p>
   */
  protected async fillLivePrice(): Promise<void> {
    this.fetchingPrice.set(true);
    try {
      const product = await lastValueFrom(this.products.getProductById(this.productId()));
      this.sale.set({ salePrice: product.price });
    } catch {
      // Reported by the interceptor; nothing to undo here.
    } finally {
      this.fetchingPrice.set(false);
    }
  }

  // ── Selling under cost ───────────────────────────────────────────────
  /**
   * The loss the server reported, or null while there is nothing to ask. Only an owner reaches it:
   * the seller floor refuses staff first, with no way past.
   */
  protected readonly belowCost = signal<BelowCostLine[] | null>(null);

  /** True while the resend is in flight — the dialog locks all four of its exits on it. */
  private readonly resending = signal(false);

  protected onBelowCostVisible(visible: boolean): void {
    if (!visible) this.belowCost.set(null);
  }

  /** The owner means it: the same fiş again, with the loss agreed to. */
  protected acceptLoss(): void {
    void this.send(this.saleForm, true);
  }

  /**
   * One cash fiş for one piece, sent at most twice: plainly, then with the loss agreed to.
   *
   * <p>The cash tender is the price itself — on a money tender the quantity is the amount and the
   * unit price is 1 — so the fiş settles in full and leaves nothing on any account.</p>
   */
  private async send(
    field: FieldTree<AgreedSale>,
    acceptLoss = false,
  ): Promise<TreeValidationResult> {
    // Non-null: the sell button is disabled without a drawer, and `submit()` touches the tree
    // before it reads the price's validity.
    const vaultId = this.vaultId()!;
    const price = this.sale().salePrice!;
    const currency = this.currency();

    if (acceptLoss) this.resending.set(true);

    // The rate snapshot this fiş is sealed on, opened as it is sent — the server refuses a fiş that
    // names none.
    let rateLockId: string;
    try {
      rateLockId = (await lastValueFrom(this.valuations.openRateLock())).id;
    } catch {
      // Reported by the interceptor. Empty rather than an error on the form, for `submitToApi`'s own
      // reason: an error would leave the form invalid and the next press of "Nakit Sat" dead.
      this.resending.set(false);
      return [];
    }

    const command: CompleteSaleDocumentCommand = {
      vaultId,
      customerId: this.customer()?.id ?? null,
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
    };

    let losses: BelowCostLine[] | null = null;
    const failure = await submitToApi(
      field,
      (o) => this.sales.completeSale(command, o),
      (error) => {
        const reported = belowCostLosses(error);
        if (reported && !acceptLoss) {
          losses = reported.map((loss) => ({ ...loss, label: this.productLabel() }));
        }
      },
    );

    this.resending.set(false);
    this.belowCost.set(losses);

    if (failure) return failure;

    this.toast.success(this.t('sale.completed'));
    this.visible.set(false);
    this.saved.emit();
    return undefined;
  }

  /** Locked while either send is in flight, so the owner cannot agree to the same loss twice. */
  protected readonly busy = computed(() => this.saleForm().submitting() || this.resending());
}
