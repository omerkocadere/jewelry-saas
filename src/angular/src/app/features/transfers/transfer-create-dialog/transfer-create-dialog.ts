import {
  afterRenderEffect,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { ProductDto, ProductSummaryDto } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { TransferRequestsService } from '@core/api/transfer-requests/transfer-requests.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { injectScanner, type ScanSource } from '@core/scanning';
import { TransferAlertsStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { AppDialog, ImagePreview } from '@shared/ui';
import { PRODUCT_CODE_MAX_LENGTH, PRODUCT_CODE_MIN_LENGTH } from '@core/constants';
import { ButtonDirective } from 'primeng/button';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tab, TabList, TabPanel, TabPanels, Tabs } from 'primeng/tabs';
import { Textarea } from 'primeng/textarea';
import { lastValueFrom } from 'rxjs';

/** Minimal shape needed to display and submit a product in the dialog. */
interface MoveItem {
  id: number;
  code: string;
  productName?: string | null;
  storeId: number;
  storeName: string;
  thumbnailUrl?: string | null;
  previewUrl?: string | null;
}

/** The image a row shows, from whichever of the two product shapes the caller has. */
interface RowImage {
  smallUrl?: string | null;
  mediumUrl?: string | null;
  largeUrl?: string | null;
}

/**
 * The two ways a product reaches the list — pre-selected (`ProductSummaryDto.mainImage`) and scanned
 * (`ProductDto.images[0]`) — differ only in where the image sits, so the mapping takes it separately
 * rather than existing twice.
 */
function toMoveItem(
  product: Pick<MoveItem, 'id' | 'code' | 'productName' | 'storeId' | 'storeName'>,
  image: RowImage | null | undefined,
): MoveItem {
  return {
    id: product.id,
    code: product.code,
    productName: product.productName,
    storeId: product.storeId,
    storeName: product.storeName,
    thumbnailUrl: image?.smallUrl ?? null,
    previewUrl: image?.largeUrl ?? image?.mediumUrl ?? null,
  };
}

/** Active tab — 'hid' for HID/camera scanner, 'code' for manual keyboard entry. */
type ScanMode = 'hid' | 'code';

/**
 * Creates a transfer request: pick the products (pre-selected, scanned or typed), pick the target
 * store, submit.
 *
 * Lives under `transfers/` rather than `products/` because that is what it does — nothing moves when
 * this succeeds, a `Pending` request is created and the stock stays put until someone approves it in
 * `transfer-detail-dialog`. The product list is simply one of the two places you can start one from;
 * the other is the transfer list's "scan transfer" button, which opens it with no pre-selection.
 */
@Component({
  selector: 'app-transfer-create-dialog',
  templateUrl: './transfer-create-dialog.html',
  // The declarables, not their NgModules: a module drags everything it re-exports into this chunk,
  // and this dialog is pulled into both the products and the transfers bundles.
  imports: [
    AppDialog,
    FormsModule,
    ButtonDirective,
    ImagePreview,
    Select,
    InputText,
    Textarea,
    TableModule,
    Tabs,
    TabList,
    Tab,
    TabPanels,
    TabPanel,
  ],
})
export class TransferCreateDialog {
  readonly visible = model<boolean>(false);
  /** Pre-selected products. Defaults to empty so the dialog can be opened in scan-first mode. */
  readonly selectedProducts = input<ProductSummaryDto[]>([]);
  /** Emitted after the request is created, so the opener can refresh its list. */
  readonly created = output<void>();

  private readonly transfers = inject(TransferRequestsService);
  // `productsApi`, because `products` below is the list being assembled in the dialog.
  private readonly productsApi = inject(ProductsService);
  private readonly toast = inject(ToastHelper);
  private readonly lookup = inject(LookupData);
  private readonly transferAlerts = inject(TransferAlertsStore);
  protected readonly t = injectT();

  // All dialog state resets when visible changes — linkedSignal guarantees this.
  protected readonly scanMode = linkedSignal<boolean, ScanMode>({
    source: this.visible,
    computation: () => 'hid',
  });
  protected readonly targetStoreId = linkedSignal<boolean, number | null>({
    source: this.visible,
    computation: () => null,
  });
  protected readonly description = linkedSignal<boolean, string>({
    source: this.visible,
    computation: () => '',
  });

  // Product list — seeded from the input on open; can be mutated by scanning/removing.
  protected readonly products = linkedSignal<boolean, MoveItem[]>({
    source: this.visible,
    computation: () => this.selectedProducts().map((p) => toMoveItem(p, p.mainImage)),
  });

  // Source store is always inferred from the first product — never set explicitly.
  protected readonly sourceStoreId = computed(() => this.products()[0]?.storeId ?? null);
  protected readonly sourceStoreName = computed(() => this.products()[0]?.storeName ?? null);

  protected readonly availableStores = computed(() =>
    this.lookup.stores().filter((s) => s.id !== this.sourceStoreId()),
  );

  // Code entry tab state
  protected readonly scanCode = signal('');
  protected readonly inProgress = signal(false);
  /** For the input's `maxlength`, so the template does not carry a second copy of the number. */
  protected readonly maxCodeLength = PRODUCT_CODE_MAX_LENGTH;

  /**
   * Live only while the dialog is open on its scanner tab.
   *
   * The code tab is excluded because there the user is typing into a field, and the reader ignores
   * keystrokes aimed at one anyway — that tab reaches the same queue through
   * {@link Scanner.submit}. Opening this dialog over the product list quietly takes the reader from
   * it and closing hands it back; neither side has to know about the other.
   */
  protected readonly scanner = injectScanner({
    intercept: true,
    enabled: computed(() => this.visible() && this.scanMode() === 'hid'),
    handle: (code, source) => this.addProduct(code, source),
  });

  /**
   * The code tab's input.
   *
   * It resolves, despite an earlier note here insisting it could not because `p-dialog` portals the
   * panel to a `div` under `<body>`. Projection moves where a node *renders*, not which view
   * *declares* it, and a view query follows the declaring view — measured: the query is non-null
   * from the moment the dialog opens, because `p-tabs` renders every panel rather than only the
   * selected one. That is also why it cannot be the trigger: it never changes.
   */
  private readonly scanInput = viewChild<ElementRef<HTMLInputElement>>('scanInput');

  constructor() {
    // Focus is a non-reactive API, which is the one thing an after-render effect is for.
    //
    // `scanMode` is the dependency because it is the only thing that changes — the element is there
    // all along, just inside a panel PrimeNG keeps hidden until its tab is picked, and `.focus()` on
    // a hidden element is a silent no-op. `afterRenderEffect` and not `effect` for the same reason:
    // the class that reveals the panel is written during render, so a plain effect would fire while
    // it is still hidden. That is what the `setTimeout` this replaces was really compensating for.
    afterRenderEffect(() => {
      if (this.scanMode() !== 'code') return;
      this.scanInput()?.nativeElement.focus();
    });
  }

  /**
   * Code tab — the user typed a code and pressed Enter. Same queue as a scan.
   *
   * The floor is `Scanner.submit`'s, not a `minlength` on the input: that attribute does not stop
   * typing, it only marks the field invalid during a form submit, and this field submits on Enter
   * with no form around it. Pressing Enter on an empty field is not an error, so it just returns.
   */
  protected onScanKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Enter') return;
    event.preventDefault();

    const code = this.scanCode().trim();
    if (!code) return;
    if (!this.scanner.submit(code)) {
      this.toast.warn(
        this.t('validation.minLength', {
          field: this.t('productMove.codeScanLabel'),
          minLength: PRODUCT_CODE_MIN_LENGTH,
        }),
      );
      return;
    }

    this.scanCode.set('');
  }

  protected removeProduct(id: number): void {
    this.products.update((list) => list.filter((p) => p.id !== id));
  }

  /** Why this product cannot join the request, or `null` if it can. */
  private rejectionReason(product: ProductDto): 'duplicate' | 'sold' | 'wrongStore' | null {
    // By canonical product ID, not by code — the same item can be reached by either code type.
    if (this.products().some((p) => p.id === product.id)) return 'duplicate';
    if (product.state === 'Sold') return 'sold';
    // All products in a single request must come from the same source store.
    const sourceId = this.sourceStoreId();
    if (sourceId !== null && product.storeId !== sourceId) return 'wrongStore';
    return null;
  }

  /**
   * Looks a code up and adds it to the request, or says why it cannot.
   *
   * Awaited by the scanner, so a second item swept a moment later waits for this rather than being
   * dropped. That is also why the lookup is imperative even though it is a GET, where the house rule
   * says reads go through `rxResource`: a resource models *the current value of X for these params*,
   * and there is no X here — the result is folded into `products` or turned into a toast and
   * forgotten. Nor is there a way to await one; the scanner queues on the returned promise.
   *
   * The code type follows the source. A reader may produce either a ShortCode off a QR label or a
   * barcode, so `Auto` lets the backend decide by Sqids round-trip. A code read off a printed tag
   * by eye is a product code and nothing else, and `ProductCode` says so — `Auto` there would put
   * it through ShortCode detection, and a value that happens to decode is looked up **across
   * tenants** (`ScanProductQuery` drops the tenant filter on that branch).
   */
  private async addProduct(code: string, source: ScanSource): Promise<void> {
    const codeType = source === 'typed' ? 'ProductCode' : 'Auto';
    const product = await lastValueFrom(this.productsApi.scanProduct(code, { codeType }));
    const reason = this.rejectionReason(product);
    if (reason) {
      // A toast, and it names the product: with a reader in hand you are looking at the tray, not
      // the screen, and a line of text rewritten in place says nothing about which item bounced.
      this.toast.warn(this.t(`productMove.scanError.${reason}`, { code: product.code }));
      return;
    }
    this.products.update((list) => [...list, toMoveItem(product, product.images?.[0])]);
  }

  protected async submit(): Promise<void> {
    const targetStoreId = this.targetStoreId();
    if (!targetStoreId || this.products().length === 0 || this.inProgress()) return;

    this.inProgress.set(true);
    try {
      await lastValueFrom(
        this.transfers.createTransferRequest({
          targetStoreId,
          productIds: this.products().map((p) => p.id),
          description: this.description() || null,
        }),
      );
    } catch {
      // Keep the dialog open with the scanned list intact; the interceptor reported why.
      return;
    } finally {
      this.inProgress.set(false);
    }

    this.toast.success(this.t('transferRequest.createSuccess'));
    this.transferAlerts.refresh();
    this.visible.set(false);
    this.created.emit();
  }
}
