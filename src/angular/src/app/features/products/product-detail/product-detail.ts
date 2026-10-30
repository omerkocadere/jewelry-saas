import { Location, NgOptimizedImage, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import type { DisplayCurrency, ProductDto, ScanCodeType } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { PressToReveal } from '../shared/press-to-reveal';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { injectScanner } from '@core/scanning';
import { SessionStore } from '@core/state';
import {
  CLOSE_BUTTON_PROPS,
  ConfirmDialogHelper,
  DrawerScrollBlocker,
  injectModalHistory,
} from '@core/ui';
import { hasEarlierScreen } from '@core/utils/earlier-screen';
import { QuickSaleDialog } from '@features/products/quick-sale-dialog/quick-sale-dialog';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { WhatsappButton } from '@shared/ui';
import { GramPipe, SettlementPipe } from '@shared/money';
import { getKaratFineness, getKaratLabel } from '@shared/utils/product-helpers';
import { ProductHasFigures } from '../shared/product-has-figures/product-has-figures';
import { ProductSaleOutcome } from '../shared/product-sale-outcome/product-sale-outcome';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { ChevronLeft } from '@primeicons/angular/chevron-left';
import { ChevronRight } from '@primeicons/angular/chevron-right';
import { GalleryModule } from 'primeng/gallery';
import { SkeletonModule } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';

/**
 * Product view states for state machine pattern
 * - loading: Loading skeleton
 * - error: Error message
 * - draft-editable: Draft product with admin edit capabilities
 * - draft-readonly: Draft product, read-only (guest/non-owner)
 * - active: Published product view
 */
type ProductViewState = 'loading' | 'error' | 'draft-editable' | 'draft-readonly' | 'active';

/**
 * One row of the product detail list. `type` picks the renderer, so `value` narrows with it: the
 * template's `@switch` is what proves to the compiler that `| gram` and `| appCurrency` are handed a
 * number. A single `value: string | number` instead pushed that check into the pipes, which is why
 * both of them used to accept a string they can never actually be given here.
 *
 * `'pure-metal'` was a fourth variant that never had its own branch — it rendered through the same
 * default arm as `'weight'` from the day it was added, so it is one of these.
 *
 * A fine gram is a `'weight'` too: every gram, weighed or fine, prints at two decimals.
 */
type DetailItem =
  | { type: 'text'; label: string; value: string | null }
  | {
      type: 'currency';
      label: string;
      value: number | null;
      currencyCode?: DisplayCurrency;
      provider?: string | null;
    }
  | { type: 'weight'; label: string; value: number | null };

@Component({
  selector: 'app-product-detail',
  templateUrl: './product-detail.html',
  host: {
    '(document:keydown.escape)': 'onEscape()',
  },
  imports: [
    PressToReveal,
    ProductHasFigures,
    ProductSaleOutcome,
    NgTemplateOutlet,
    NgOptimizedImage,
    SettlementPipe,
    GramPipe,
    SkeletonModule,
    ProductFormDialog,
    QuickSaleDialog,
    GalleryModule,
    ChevronLeft,
    ChevronRight,
    ButtonDirective,
    DrawerModule,
    RouterLink,
    DrawerScrollBlocker,
    Tooltip,
    WhatsappButton,
  ],
})
export class ProductDetail {
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  /**
   * Product code supplied by the parent or the Angular router.
   *   - Drawer mode: product-list / kiosk updates this input when a product is selected.
   *   - Standalone: router binds the URL param :shortCode via withComponentInputBinding().
   *
   * input() returns InputSignal<T> — no .set() method exists. This component
   * NEVER writes to shortCode in any mode; TypeScript enforces this at compile time.
   */
  shortCode = input<string | null>(null);
  /** When set, bypasses scanProduct and loads the product via the authenticated getProductById endpoint. */
  productId = input<number | null>(null);
  /** Optional pre-loaded product from a parent that already fetched it (AI Studio holds it for its banner +
   *  source picker). When set, the initial view shows it directly instead of repeating the same getProductById
   *  the parent just made; any reload (edit / mark-sold / rescan) clears it and re-fetches fresh via productId,
   *  so stale data never lingers. Callers that omit it fetch exactly as before. */
  productSeed = input<ProductDto | null>(null);
  visible = model<boolean>(true);
  drawerMode = input<boolean>(false);

  productSaved = output<void>();

  constructor() {
    // The drawer registers itself, so none of the six screens that open it has to. Only a modal in
    // drawer mode: on `/product/:shortCode` this is the page itself, and pushing a history entry
    // for it would make Back a no-op the first time it is pressed.
    injectModalHistory(
      computed(() => this.drawerMode() && this.visible() !== false),
      () => {
        // Always closes: the drawer reads, it does not write, so there is nothing in flight to wait
        // for. `true` is what tells `ModalHistory` the Back press was spent.
        this.visible.set(false);
        return true;
      },
    );
  }

  private readonly client = inject(ProductsService);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  /**
   * True while the owner is holding the price down.
   *
   * <p>Deliberately not persisted anywhere — not in a signal that survives navigation, not in
   * storage. Leaving the screen and coming back starts covered, because the reason it is covered is
   * a person standing at the counter and they do not leave when the route does.</p>
   */
  protected readonly peeking = signal(false);

  /**
   * The header buttons style their own hover, so PrimeNG's must not paint over it. A field and not
   * a template `@let`: `@let` re-evaluates every change detection, and a fresh `dt` identity makes
   * `ButtonDirective` regenerate its scoped theme CSS and clear the global style cache — four times
   * a tick here, on a screen that re-renders on every kiosk scan.
   */
  protected readonly noHoverFill = {
    'text.primary.hover.background': 'transparent',
    'text.primary.active.background': 'transparent',
  };

  /**
   * Writable copy of shortCode via linkedSignal — drives the API call.
   * Auto-syncs when shortCode changes (set by parent / router), but this component
   * can also write to it directly.
   *
   * Why not use shortCode directly? InputSignal<T> has no .set() — it can't be written.
   * Drawer mode: parent sets shortCode → currentCode syncs → resource re-fetches.
   * Standalone: barcode scan → currentCode.set(code). shortCode stays as the original URL value.
   */
  private readonly currentCode = linkedSignal(() => this.shortCode());

  /**
   * How far a scanned code may be looked up, which this component alone straddles.
   *
   * <p>Standalone it <i>is</i> the printed label's route (`/p/{shortCode}`): whoever points a phone
   * at a ring in a window has no session and no tenant, and the label resolving is the entire
   * feature. That is the one place in the app that asks for `AnyTenant`.</p>
   *
   * <p>As a drawer it is a panel on the tenant's own screens — the product list and the kiosk — where
   * another tenant's piece is not an answer to anything and putting a stranger's catalogue on a
   * staff screen is the whole thing the default exists to prevent.</p>
   */
  private readonly scanReach = computed<ScanCodeType>(() =>
    this.drawerMode() ? 'OwnTenant' : 'AnyTenant',
  );

  /** Writable copy of {@link productSeed}: any reload clears it so the id-backed resource takes over with
   *  fresh data (while a seed is present the resource stays idle, avoiding the duplicate initial fetch). */
  private readonly seed = linkedSignal(() => this.productSeed());

  /**
   * Fetches the product — by id when the parent supplies one, by scanned code otherwise.
   * Re-fetches automatically when currentCode changes.
   *
   * Idle whenever there is nothing to ask for: a parent-supplied seed already backs the view, or no
   * scan has produced a code yet. Both cases used to reach `stream` and return EMPTY, which completes
   * without emitting — rxResource turns that into RuntimeError 991 ("Resource completed before
   * producing a value"), so the resource sat in an *error* state, not the idle one it looked like.
   */
  private readonly productResource = rxResource({
    // Annotated so the two branches stay a discriminated union; inferred, TypeScript widens them
    // into one object with both keys optional and `'id' in params` no longer narrows.
    params: (): { id: number } | { code: string } | undefined => {
      if (this.seed()) return undefined;
      const id = this.productId();
      if (id) return { id };
      const code = this.currentCode();
      return code ? { code } : undefined;
    },
    // Suppressed: the template draws its own not-found panel for a failed read — a deleted piece's
    // label, an unknown code scanned into the drawer — and a toast on top of it says it twice.
    stream: ({ params }) =>
      'id' in params
        ? this.client.getProductById(params.id, undefined, suppressErrors())
        : this.client.scanProduct(params.code, { codeType: this.scanReach() }, suppressErrors()),
  });

  // Exposed reactive state from resource. Prefer the parent-supplied seed (already fetched); the resource
  // backs the fetch paths (scan, id, or a post-edit reload once the seed is cleared).
  readonly product = computed(
    () => this.seed() ?? (this.productResource.hasValue() ? this.productResource.value() : null),
  );
  readonly loading = computed(() => this.productResource.isLoading());
  // Always reflect the latest error — including after a failed reload where hasValue() may still be true.
  readonly error = computed(() => this.productResource.error()?.message ?? null);

  // Dialog state
  readonly createOrEditDialogVisible = signal(false);
  readonly editProductId = signal<number | null>(null);
  readonly quickSaleVisible = signal(false);

  /** Either of this component's own dialogs is open, and both carry text fields. */
  private readonly ownDialogOpen = computed(
    () => this.createOrEditDialogVisible() || this.quickSaleVisible(),
  );

  /**
   * This component owns the reader when it is the page (`/product/:shortCode`) — **and** whenever one
   * of its own dialogs is open, even in drawer mode.
   *
   * In drawer mode the parent — product-list or the kiosk — is already scanning and feeds
   * `shortCode` down; listening here as well would double every lookup and fight the parent for
   * ownership of the code. But staying *disabled* while a dialog is open left the parent scanning:
   * a tag passing the reader mid-edit re-pointed `selectedProductShortCode`, and the open
   * Mark-as-Sold dialog — bound to `product()!.id` — followed it to a different product, so Confirm
   * sold the wrong one. The kiosk's `intercept: true` also stayed active and swallowed the Space and
   * Enter that operate the dialog's own buttons.
   *
   * Registering last is what fixes both: the hub gives the reader to the **last enabled target**, so
   * claiming it here takes it off the parent for exactly as long as the dialog is up. `handle` then
   * ignores the code — the point is to park the reader, not to act on it. `intercept` stays off, so
   * the keyboard reaches the dialog. Enabling does not wake a camera: `camera.resume()` returns
   * early unless the user had already switched one on.
   */
  private readonly scanner = injectScanner({
    enabled: computed(() => this.ownDialogOpen() || !this.drawerMode()),
    handle: (code) => {
      // Reader parked: a dialog of ours owns the keyboard, and re-targeting it mid-edit is the bug.
      if (this.ownDialogOpen()) return;
      // Same product rescanned: the code did not change, so the resource will not refetch by
      // itself. Force it, to pick up a moved exchange rate.
      if (this.currentCode() === code) this.refetch();
      else this.currentCode.set(code);
    },
  });

  // Product details computation
  readonly productDetails = computed<DetailItem[]>(() => {
    const p = this.product();
    if (!p) return [];

    const details: DetailItem[] = [
      { type: 'text', label: this.t('productDetail.category'), value: p.categoryName },
      { type: 'text', label: this.t('productDetail.productCode'), value: p.code },
    ];

    if (p.pricingMode !== 'FixedCost') {
      const karatLabel = getKaratLabel(p.purity);
      details.push(
        { type: 'text', label: this.t('productDetail.purity'), value: karatLabel },
        {
          type: 'currency',
          label: this.t('productDetail.exchangeRate'),
          value: p.metalRateDisplay ?? null,
          currencyCode: p.currencyCode ?? undefined,
          provider: p.metalRateProvider ?? null,
        },
        { type: 'weight', label: this.t('productDetail.weight'), value: p.grossWeight ?? null },
        { type: 'weight', label: this.t('productDetail.netWeight'), value: p.netWeight ?? null },
      );

      if (this.showsFineMetal() && p.purity != null && p.netWeight != null) {
        details.push({
          type: 'weight',
          label:
            p.metalType === 'Gold'
              ? this.t('productDetail.fineGoldWeight')
              : this.t('productDetail.fineSilverWeight'),
          value: getKaratFineness(p.purity) * p.netWeight,
        });
      }
    }

    // Measurement (ring size, necklace length, etc.) — shown for any pricingMode when category has a measurement type
    if (p.measurementValue != null && p.categoryMeasurementType !== 'None') {
      const measurementLabel = (() => {
        switch (p.categoryMeasurementType) {
          case 'Size':
            return this.t('productForm.measurementSize');
          case 'Length':
            return this.t('productForm.measurementLength');
          case 'Width':
            return this.t('productForm.measurementWidth');
          case 'Diameter':
            return this.t('productForm.measurementDiameter');
          default:
            return this.t('productDetail.measurementValue');
        }
      })();
      // Stringified here rather than widening `text` to take a number: a ring size is shown as
      // authored (14, 18.5), with no locale formatting, which is what interpolation already did.
      details.push({
        type: 'text',
        label: measurementLabel,
        value: p.measurementValue.toString(),
      });
    }

    return details;
  });

  // State Machine - Computed Signal (Reactive)
  readonly viewState = computed<ProductViewState>(() => {
    // Nothing to fetch yet — the resource is idle, so it reports neither loading nor error and
    // would fall through to 'error' below on a null product. Show the skeleton instead.
    if (!this.currentCode() && !this.productId() && !this.seed()) return 'loading';
    // Only show skeleton on initial load — preserve existing product during background reload.
    if (this.loading() && !this.product()) return 'loading';
    if (this.error()) return 'error';
    const p = this.product();
    if (!p) return 'error';

    if (p.state === 'Draft') {
      return !!p.isOwner && this.session.canEditProduct(p.storeId)
        ? 'draft-editable'
        : 'draft-readonly';
    }

    return 'active';
  });

  /** Alias — `session` is private, so the template cannot reach it. The template's `@if` carries why. */
  readonly isAuthenticated = this.session.isAuthenticated;

  // Derived State (Computed)
  readonly showAdminFeatures = computed(
    () => !!this.product()?.isOwner && this.session.canEditProduct(this.product()?.storeId),
  );

  /**
   * Whether the piece's fine metal (its has: fineness × net weight) is listed among the details. The
   * owner's admins read it, and so does the platform, read-only: a SuperAdmin is never another tenant's
   * owner, so none of the owner's writes come with it. A customer, a seller and another tenant do not.
   */
  readonly showsFineMetal = computed(() => this.showAdminFeatures() || this.session.isSuperAdmin());

  /** Whether the current user can mark this product as sold / available. */
  readonly showMarkSoldFeatures = computed(
    () => !!this.product()?.isOwner && this.session.canMarkSold(this.product()?.storeId),
  );
  /**
   * Whether a "Sat" button is on screen. The quick-sale dialog is mounted only then: it reads the
   * drawers as it is created, so a piece nobody can sell from here costs no request.
   */
  readonly canQuickSell = computed(
    () => this.showMarkSoldFeatures() && this.product()?.state === 'Active',
  );
  readonly showSaleInfo = computed(
    () => this.product()?.state === 'Sold' && this.session.canSeeEarnings(),
  );
  readonly isDraft = computed(() => this.product()?.state === 'Draft');
  /**
   * Gallery slides. The DTO types every URL as optional, so entries without a full-size image are
   * dropped here and the rest are narrowed — the old Galleria template took `any`, which hid this.
   */
  readonly images = computed(() =>
    (this.product()?.images ?? [])
      .filter((i) => i.largeUrl)
      .map((i) => ({ largeUrl: i.largeUrl!, smallUrl: i.smallUrl ?? i.largeUrl! })),
  );

  /**
   * Public method to reload product data
   * Call this from parent component after product updates
   */
  reloadProduct(): void {
    this.refetch();
  }

  /** Reload fresh from the server. Drops any parent-supplied seed first so the id-backed resource actually
   *  re-fetches — while a seed is present the resource is idle, so a bare reload() would be a no-op. */
  private refetch(): void {
    this.seed.set(null);
    this.productResource.reload();
  }

  close(): void {
    this.navigateOnClose();
  }

  /**
   * Closes like the X button — except while one of this component's own dialogs is open. Both
   * dialogs carry their own Escape-to-close; without this guard, the same keypress would also
   * bubble up to this document-level listener and close the drawer/page underneath them.
   */
  onEscape(): void {
    if (!this.ownDialogOpen()) {
      this.navigateOnClose();
    }
  }

  onDrawerHide(): void {
    // Fires when PrimeNG closes internally (backdrop click).
    this.navigateOnClose();
  }

  private navigateOnClose(): void {
    if (this.drawerMode()) {
      // Drawer mode: just hide — parent component controls the URL.
      this.visible.set(false);
    } else if (hasEarlierScreen(this.location)) {
      // Page mode: back to the screen of the app it was opened from; home when there is none — a
      // printed QR code's page opened cold, or a reload. Not `history.length`, which also counts
      // what the tab held before the app and would step back out onto it.
      this.location.back();
    } else {
      this.router.navigate(['/home']);
    }
  }

  goHome(): void {
    // Do NOT set visible=false before navigating. PrimeNG Drawer's onDestroy()
    // only calls destroyModal() — which removes the mask from document.body —
    // when this.visible === true at destroy time. Setting visible=false first
    // starts the leave-animation; the router then destroys the component before
    // animationend fires, so destroyModal() is never called and the backdrop is
    // permanently orphaned in the DOM.
    this.router.navigate(['/home']);
  }

  openEditDialog(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.editProductId.set(productId);
    this.createOrEditDialogVisible.set(true);
  }

  /** AI Studio product path: open the create page with this product's gallery as the source picker. */
  openAiStudio(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.router.navigate(['/ai-studio'], { queryParams: { productId } });
  }

  onProductSaved(): void {
    this.createOrEditDialogVisible.set(false);
    // Reload product data after save
    this.refetch();
    // Notify parent (e.g. product-list) so it can reload the table too
    this.productSaved.emit();
  }

  openQuickSale(): void {
    if (!this.product()) return;
    this.quickSaleVisible.set(true);
  }

  /**
   * Rings the piece up at the till. The code rides in the URL rather than a shared store, so the till
   * is the one that looks it up and judges it — sold, already in the basket — through the path a
   * reader takes, and opens an empty till on a drawer of the piece's own store, as the quick sale
   * does (`SaleDraft.drawerFor`).
   *
   * No `visible.set(false)` first, for the reason {@link goHome} gives.
   */
  sellAtTill(): void {
    const code = this.product()?.code;
    if (!code) return;

    this.router.navigate(['/pos'], { queryParams: { scan: code } });
  }

  onQuickSaleSaved(): void {
    this.refetch();
    this.productSaved.emit();
  }

  confirmMarkAsAvailable(): void {
    const p = this.product();
    if (!p) return;

    this.confirmationHelper.confirmAction(() => this.client.markAsAvailable(p.id), {
      header: this.t('productDetail.markAsAvailable'),
      message: this.t('productDetail.confirmMarkAsAvailable'),
      severity: 'warn',
      acceptLabel: this.t('productDetail.markAsAvailable'),
      acceptIcon: 'pi pi-replay',
      acceptSeverity: 'warn',
      successMessage: this.t('productDetail.markAsAvailableSuccess'),
      messageHeader: this.t('productDetail.markAsAvailable'),
      onSuccess: () => {
        this.refetch();
        this.productSaved.emit();
      },
    });
  }
}
