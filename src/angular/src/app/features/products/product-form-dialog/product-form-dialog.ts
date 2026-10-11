import { DecimalPipe } from '@angular/common';
import { HttpClient, HttpEvent } from '@angular/common/http';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  disabled,
  form,
  hidden,
  maxLength,
  min,
  minLength,
  pattern,
  validate,
} from '@angular/forms/signals';
import type {
  CategoryMeasurementType,
  DisplayCurrency,
  Karat,
  MetalType,
  PricingMode,
  ProductDto,
  ProductImageDto,
  ProductState,
  UsageInfoDto,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import {
  MAX_MONEY_AMOUNT,
  PRODUCT_CODE_MAX_LENGTH,
  PRODUCT_CODE_MIN_LENGTH,
} from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { CURRENCY_OPTIONS, formatGrams, GramPipe } from '@shared/money';
import { SIGNAL_FORM, atLeast, atMost, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog, Explain } from '@shared/ui';
import {
  deriveCostFromWorkmanship,
  deriveWorkmanshipFromCost,
  fromMilyem,
  getKaratFinenessMark,
  getKaratNumericValue,
  getMetalTypeOptions,
  getPricingModeOptions,
  getProductStateOptions,
  KARAT_OPTIONS,
  toMilyem,
} from '@shared/utils/product-helpers';
import { holdingsOf, valuableRefOf } from '@shared/valuables/valuable';
import { Checkbox } from 'primeng/checkbox';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';
import { ProgressSpinner } from 'primeng/progressspinner';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Textarea } from 'primeng/textarea';
import { Observable, tap } from 'rxjs';
import { ProductImageUpload } from './product-image-upload/product-image-upload';
import { UploadProgressTracker } from './upload-progress-tracker';

/**
 * What the form edits. `cost` is the one member the server never sees: it is the workmanship read on
 * the other scale (`workmanship + fineness(purity)`), and it lives in the model because a
 * `p-inputnumber` is driven through a value accessor and so needs a field to bind to.
 */
interface ProductFormModel {
  code: string;
  regenerateCode: boolean;
  customBarcode: string;
  pricingMode: PricingMode;
  metalType: MetalType;
  purity: Karat | null;
  grossWeight: number | null;
  netWeight: number | null;
  workmanship: number | null;
  cost: number | null;
  fixedCost: number | null;
  fixedCostCurrency: DisplayCurrency | null;
  categoryId: number | null;
  storeId: number | null;
  profitMargin: number | null;
  productName: string;
  description: string;
  state: ProductState;
  isPublic: boolean;
  measurementValue: number | null;
  /**
   * The drawer whose unbarcoded goods a new piece is labelled out of, or `null` for a piece that
   * did not come out of one. Create only — see {@link ProductFormDialog.sourceVaultOptions}.
   */
  sourceVaultId: number | null;
}

// Image order format constants (must match backend)
const IMAGE_ORDER_FORMAT = {
  EXISTING_PREFIX: 'existing:',
  NEW_PREFIX: 'new:',
} as const;

// HttpClient is used directly for multipart/form-data uploads — the generated client cannot express
// a [FromForm] body whose file lives inside the bound command record.
const PRODUCT_API = {
  CREATE: '/api/products',
  UPDATE: (id: number) => `/api/products/${id}`,
} as const;

@Component({
  selector: 'app-product-form-dialog',
  imports: [
    AppDialog,
    Checkbox,
    DecimalPipe,
    Explain,
    FloatLabel,
    GramPipe,
    InputNumber,
    InputText,
    Message,
    ProductImageUpload,
    ProgressBar,
    ProgressSpinner,
    SIGNAL_FORM,
    Select,
    SelectButton,
    Textarea,
    UsageIndicator,
  ],
  templateUrl: './product-form-dialog.html',
  styleUrl: './product-form-dialog.css',
  providers: [UploadProgressTracker],
})
export class ProductFormDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  private readonly imageUpload = viewChild<ProductImageUpload>('imageUpload');
  readonly visible = model.required<boolean>();
  readonly productId = input<number | null>(null);
  readonly productUsage = input<UsageInfoDto | undefined>(undefined);
  readonly saved = output<void>();

  private readonly api = inject(ProductsService);
  private readonly vaults = inject(VaultsService);
  private readonly http = inject(HttpClient);
  private readonly toast = inject(ToastHelper);
  private readonly sessionStore = inject(SessionStore);
  protected readonly lookup = inject(LookupData);
  protected readonly t = injectT();
  protected readonly upload = inject(UploadProgressTracker);

  protected readonly isEditMode = computed(() => !!this.productId());
  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('productForm.editTitle') : this.t('productForm.createTitle'),
  );

  // ── Upload Phase Text ─────────────────────────────────────────────────
  // The tracker owns upload state; only the localized phase label lives here (i18n stays in the view).
  protected readonly uploadPhaseText = computed(() =>
    this.t(this.upload.processing() ? 'productForm.processingImages' : 'productForm.uploading'),
  );

  // Pass-through for the bar. `!` because the preset's height and radius tokens out-specify a plain
  // class (PrimeNG's own template example does the same); `aria-label` names the progressbar role,
  // which a `[attr.aria-label]` on `<p-progressbar>` would put on the host instead. Hoisted so the
  // object is built once per phase, not once per change-detection pass.
  protected readonly uploadBarPt = computed(() => ({
    root: { class: 'h-2! rounded-full!', 'aria-label': this.uploadPhaseText() },
    value: { class: 'bg-accent-info! rounded-full!' },
  }));

  // ── Product Resource ──────────────────────────────────────────────────
  // Create mode has no id and so nothing to fetch: `undefined` params keep the resource idle,
  // rather than resolving it to a null the server was never asked for. Closed counts as nothing to
  // fetch for the same reason, which is also what makes reopening the same product a real parameter
  // change and so a fresh read, with no `reload()` to remember.
  private readonly productResource = rxResource({
    params: () => (this.visible() ? (this.productId() ?? undefined) : undefined),
    stream: ({ params }) => this.api.getProductById(params),
  });

  protected readonly isLoadingProduct = this.productResource.isLoading;
  private readonly productData = computed<ProductDto | null>(() =>
    this.productResource.hasValue() ? this.productResource.value() : null,
  );

  /**
   * The product the dialog is editing, held steady through the close animation. `p-dialog` keeps its
   * content mounted while it animates out, and closing makes the resource idle — so anything seeded
   * straight from {@link productData} would visibly empty the panel on the way out. The next *open*
   * refetches and reseeds. Both the form model and the image strip hang off this, so the guard is
   * written once.
   */
  private readonly editing = linkedSignal<ProductDto | null, ProductDto | null>({
    source: this.productData,
    computation: (product, previous) => (!this.visible() && previous ? previous.value : product),
  });

  protected readonly editingImages = computed<readonly ProductImageDto[]>(
    () => this.editing()?.images ?? [],
  );

  // ── Submit Guard ──────────────────────────────────────────────────────
  protected readonly submitEnabled = computed(() => {
    if (this.isEditMode()) return true;
    const usageData = this.productUsage();
    if (!usageData) return true;
    const limit = usageData.limits.productLimit;
    if (limit == null) return true; // null = unlimited
    return usageData.productCount < limit;
  });

  // ── Model ─────────────────────────────────────────────────────────────

  /** Where a new product lands: a stock officer's own store, or the tenant's only one. */
  private readonly defaultStoreId = computed(() => {
    if (this.sessionStore.isStockOfficer()) return this.sessionStore.storeId();
    const stores = this.lookup.stores();
    return stores.length === 1 ? stores[0].id : null;
  });

  /**
   * Blank in create mode, the loaded product in edit mode, and re-seeded from scratch every time the
   * dialog opens — the component stays mounted between products, so without that the next one
   * opened would still be showing the previous one's values.
   *
   * `visible()` is in the **source**, not just read inside the computation. In create mode `editing`
   * is `null` for the whole life of the dialog, so a source of `editing` alone never changes and the
   * model was never re-seeded: create a product, reopen "New product", and all 22 fields still held
   * the one just saved. (`ResetOnDialogClose` does not cover this — `FieldTree.reset()` clears
   * `touched`/`dirty`, never values.)
   *
   * Closing is guarded the same way {@link editing} is: `p-dialog` keeps its content mounted through
   * the close animation, so re-seeding on the way out would blank the panel on screen.
   *
   * `linkedSignal` and not an `effect` that patches the form: Angular asks outright to *"avoid using
   * effects for propagation of state changes"*.
   */
  private readonly draft = linkedSignal<
    { product: ProductDto | null; open: boolean },
    ProductFormModel
  >({
    source: () => ({ product: this.editing(), open: this.visible() }),
    computation: ({ product, open }, previous) => {
      if (!open && previous) return previous.value;
      // Defaults for *this* opening, snapshotted. A `linkedSignal` computation tracks everything it
      // reads, and both of these come off async lookups — left tracked, `stores()` landing (a cold
      // session, or `LookupData.refresh()` on an impersonation switch) re-runs this mid-edit and
      // rebuilds all 22 fields, wiping what the user had typed. Reopening picks up the newer value.
      const defaults = untracked(() => ({
        storeId: this.defaultStoreId(),
        currency: this.lookup.preferredCurrency(),
      }));
      const workmanship = toMilyem(product?.workmanship);
      const purity = product?.purity ?? null;
      return {
        code: product?.code ?? '',
        regenerateCode: false,
        customBarcode: product?.customBarcode ?? '',
        pricingMode: product?.pricingMode ?? 'GramBased',
        metalType: product?.metalType ?? 'Gold',
        purity,
        grossWeight: product?.grossWeight ?? null,
        netWeight: product?.netWeight ?? null,
        workmanship,
        cost: deriveCostFromWorkmanship(workmanship, purity),
        fixedCost: product?.fixedCost ?? null,
        fixedCostCurrency: product?.fixedCostCurrency ?? defaults.currency,
        categoryId: product?.categoryId ?? null,
        storeId: product?.storeId ?? defaults.storeId,
        profitMargin: product?.profitMargin ?? null,
        productName: product?.productName ?? '',
        description: product?.description ?? '',
        state: product?.state ?? 'Draft',
        isPublic: product?.isPublic ?? false,
        measurementValue: product?.measurementValue ?? null,
        sourceVaultId: null,
      };
    },
  });

  // ── Labelling out of unbarcoded goods ─────────────────────────────────

  /**
   * The drawers this user works, read only while a new piece is being added: an edit moves no
   * drawer, so it has no use for them. No inline error state — a failed read leaves the field
   * undrawn, which is also what a shop with no unbarcoded goods sees, and the interceptor reports it.
   */
  private readonly drawersResource = rxResource({
    params: () => (this.visible() && !this.isEditMode() ? {} : undefined),
    stream: () => this.vaults.getMyVaults(),
  });

  private readonly drawers = valueOr(this.drawersResource, []);

  /**
   * The drawers a piece of this hallmark, in this store, could be labelled out of — each with the
   * grams it still holds, which is the figure that decides whether the piece fits.
   *
   * <p>Goods taken in by weight on a stock purchase sit in a drawer as unbarcoded jewellery. Naming
   * the drawer here takes the new piece's net weight back out of it in the same save, so the drawer
   * keeps saying how much of a delivery is still unlabelled. Left unset, nothing moves — which is
   * every piece that was never bought by weight.</p>
   *
   * <p>Empty for anything that is not gram-based gold: unbarcoded goods are gold by hallmark and by
   * gram, and the server refuses any other piece (`ProductErrors.UnbarcodedSourceNeedsGoldWeight`).</p>
   */
  protected readonly sourceVaultOptions = computed(() => {
    const { pricingMode, metalType, purity, storeId } = this.draft();

    if (this.isEditMode() || pricingMode !== 'GramBased' || metalType !== 'Gold' || purity === null)
      return [];

    const unbarcoded = valuableRefOf('GoldJewelry', { purity });

    return this.drawers().flatMap((vault) => {
      if (vault.kind !== 'Drawer' || vault.storeId !== storeId) return [];

      const grams = holdingsOf(vault).quantityOf(unbarcoded);

      return grams > 0
        ? [
            {
              value: vault.id,
              label: `${vault.name} · ${formatGrams(grams, this.locale)} ${this.t('valuable.grams')}`,
            },
          ]
        : [];
    });
  });

  /**
   * The drawer actually sent: the one picked, while it is still one of the choices. A store or a
   * hallmark changed after the pick leaves the model holding a drawer that no longer applies, and
   * sending it would take grams of the wrong hallmark — or be refused for the wrong store.
   */
  private readonly sourceVaultId = computed(() => {
    const picked = this.draft().sourceVaultId;

    return this.sourceVaultOptions().some((option) => option.value === picked) ? picked : null;
  });

  // ── Category-derived state ────────────────────────────────────────────

  /**
   * Narrow the model to the one field first. `draft()` is the whole form value, so it changes on
   * every keystroke in any of the 22 fields — reading it directly here re-ran the category scan,
   * and `purityOptions` below rebuilt its array, on each of them.
   */
  private readonly selectedCategoryId = computed(() => this.draft().categoryId);

  private readonly selectedCategory = computed(() => {
    const id = this.selectedCategoryId();
    return this.lookup.categories().find((c) => c.id === id);
  });

  private readonly measurementType = computed<CategoryMeasurementType>(
    () => this.selectedCategory()?.measurementType ?? 'None',
  );

  private readonly showMeasurement = computed(() => this.measurementType() !== 'None');

  private readonly categoryMeasurementMin = computed(
    () => this.selectedCategory()?.measurementMin ?? 0,
  );

  private readonly categoryMeasurementMax = computed(
    () => this.selectedCategory()?.measurementMax ?? 999,
  );

  protected readonly measurementLabel = computed(() => {
    switch (this.measurementType()) {
      case 'Size':
        return this.t('productForm.measurementSize');
      case 'Length':
        return this.t('productForm.measurementLength');
      case 'Width':
        return this.t('productForm.measurementWidth');
      case 'Diameter':
        return this.t('productForm.measurementDiameter');
      default:
        return this.t('productForm.measurementValue');
    }
  });

  /** An existing product has been moved to another category, so its code no longer fits it. */
  private readonly categoryCodeChanged = computed(() => {
    const original = this.productData()?.categoryId ?? null;
    return original !== null && this.selectedCategoryId() !== original;
  });

  // ── Form ──────────────────────────────────────────────────────────────

  protected readonly productForm = form(
    this.draft,
    (path) => {
      // Edit mode reads the product only once the dialog is already open, so the whole tree is
      // locked until it lands — `disabledReasons` walks up from the root, so one rule covers all.
      disabled(path, { when: () => this.isLoadingProduct() });

      // Blank is allowed and means "generate one" — `\S` only rejects an all-whitespace code, and
      // every other built-in returns early on an empty value. Bounds mirror `ProductCodeRules`.
      minLength(path.code, PRODUCT_CODE_MIN_LENGTH);
      maxLength(path.code, PRODUCT_CODE_MAX_LENGTH);
      pattern(path.code, /\S/);
      disabled(path.code, { when: ({ valueOf }) => valueOf(path.regenerateCode) });

      maxLength(path.customBarcode, 50);

      // Offered only once the category has moved under an existing product. `onCategoryChange`
      // clears it on every change, so it can never still be set while hidden.
      hidden(path.regenerateCode, { when: () => !this.categoryCodeChanged() });

      // `min` on the two selects, and on nothing else in this form: a select has no bound to be
      // handed. Every number box below is bounded with `atLeast` / `atMost` instead — `min` and `max`
      // also hand the bound to the box, which moves a typed figure to it as focus leaves and lets the
      // form validate the moved figure: a weight of 0 saved as 0,001 g, a workmanship of 1500 as 999.
      // Each box keeps `[min]="0"`, which only keeps the minus sign out.
      requiredWhenTouched(path.categoryId);
      min(path.categoryId, 1);

      requiredWhenTouched(path.storeId);
      min(path.storeId, 1);
      // A stock officer's products never leave their own store, and a sold piece never leaves the one
      // it was sold from — the sales report reads that store off the card. The handler refuses both.
      disabled(path.storeId, {
        when: () => this.sessionStore.isStockOfficer() || this.isSoldCard(),
      });

      requiredWhenTouched(path.profitMargin);
      atLeast(path.profitMargin, 0);
      atMost(path.profitMargin, 10000);

      // Gram-based pricing. `hidden` rather than a second condition on every rule: a hidden field is
      // skipped by validation outright (`shouldSkipValidation` is
      // `hidden() || disabled() || readonly() || isOrphaned()`), and the template reads the same
      // flag — so one rule decides both whether a row shows and whether it has to be filled.
      // One predicate for all six, because a copy that drifts leaves a field required while
      // invisible, with nothing on screen to fix. Not a loop: the six paths have different value
      // types, so an array of them widens to a union `hidden()` will not accept.
      const notGramBased = (ctx: { valueOf: (p: typeof path.pricingMode) => PricingMode }) =>
        ctx.valueOf(path.pricingMode) !== 'GramBased';
      hidden(path.metalType, { when: notGramBased });
      hidden(path.purity, { when: notGramBased });
      hidden(path.grossWeight, { when: notGramBased });
      hidden(path.netWeight, { when: notGramBased });
      hidden(path.workmanship, { when: notGramBased });
      hidden(path.cost, { when: notGramBased });

      requiredWhenTouched(path.purity);

      requiredWhenTouched(path.grossWeight);
      atLeast(path.grossWeight, 0.01);
      atMost(path.grossWeight, 99999);

      requiredWhenTouched(path.netWeight);
      atLeast(path.netWeight, 0.01);
      atMost(path.netWeight, 99999);
      // On the net weight because that is the box to correct — the server's own
      // `LessThanOrEqualTo(GrossWeight)` rule reports it under the same name.
      validate(path.netWeight, ({ value, valueOf }) => {
        const gross = valueOf(path.grossWeight);
        const net = value();
        return gross !== null && net !== null && net > gross
          ? { kind: 'netWeightExceedsGrossWeight' }
          : undefined;
      });

      requiredWhenTouched(path.workmanship);
      atLeast(path.workmanship, 0);
      atMost(path.workmanship, 999);

      // Fixed-cost pricing — the other half of the same switch.
      const notFixedCost = (ctx: { valueOf: (p: typeof path.pricingMode) => PricingMode }) =>
        ctx.valueOf(path.pricingMode) !== 'FixedCost';
      hidden(path.fixedCost, { when: notFixedCost });
      hidden(path.fixedCostCurrency, { when: notFixedCost });

      requiredWhenTouched(path.fixedCost);
      // The server's own floor, as this box can hold it: `ProductCommandValidatorBase` says
      // `GreaterThan(0.01m)` and the box keeps two decimals, so the least figure it takes is 0,02.
      // The 0,001 that stood here was one the box cannot hold — and the one its message named.
      atLeast(path.fixedCost, 0.02);
      atMost(path.fixedCost, MAX_MONEY_AMOUNT);
      requiredWhenTouched(path.fixedCostCurrency);

      maxLength(path.productName, 200);
      maxLength(path.description, 500);

      // The form edits the card, never the sale: a sold card keeps its state, and no other card can
      // be given it here — the server refuses both (`Product.Form.SaleStateNotEditable`).
      disabled(path.state, { when: () => this.isSoldCard() });

      // The bounds belong to the category, so they are read per evaluation rather than baked in.
      hidden(path.measurementValue, { when: () => !this.showMeasurement() });
      requiredWhenTouched(path.measurementValue);
      atLeast(path.measurementValue, () => this.categoryMeasurementMin());
      atMost(path.measurementValue, () => this.categoryMeasurementMax());

      // No rule on `pricingMode`, `metalType`, `state` or `isPublic`: each is seeded and bound to a
      // control with no clear button, so it cannot be emptied and a `required` could never fire.
    },
    {
      submission: {
        action: async (field) => {
          const isUpdate = this.isEditMode();
          const formData = this.buildFormData(isUpdate);
          const files = this.imageUpload()?.getSelectedFiles() ?? [];

          if (isUpdate) {
            this.buildImageOrder(this.imageUpload()?.images() ?? [], files, formData);
            files.forEach((file) => formData.append('NewImages', file));
          } else {
            files.forEach((file) => formData.append('Images', file));
          }
          if (files.length > 0) this.upload.begin();

          const failure = await submitToApi(field, ({ context }) => {
            // NOTE: reportProgress is deprecated in Angular v22 in favor of reportUploadProgress /
            // reportDownloadProgress, but the released v22 package does NOT yet implement those
            // options in the XHR backend — it only checks req.reportProgress. Keep reportProgress
            // until Angular ships the full implementation.
            const request$: Observable<HttpEvent<number | null>> = isUpdate
              ? this.http.put<null>(PRODUCT_API.UPDATE(this.productId()!), formData, {
                  context,
                  reportProgress: true,
                  observe: 'events',
                })
              : this.http.post<number>(PRODUCT_API.CREATE, formData, {
                  context,
                  reportProgress: true,
                  observe: 'events',
                });

            // `submitToApi` keeps only the final response; the events on the way there are what
            // drive the progress bar.
            return request$.pipe(tap((event) => this.upload.handle(event)));
          });

          if (failure) {
            this.upload.reset();
            return failure;
          }

          this.toast.success(
            isUpdate ? this.t('productForm.updateSuccess') : this.t('productForm.createSuccess'),
          );
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );

  /**
   * An operation is in flight — both footer buttons wait for it, and the icon becomes a spinner.
   *
   * Deliberately excludes {@link submitEnabled}: that one is the plan's product limit, and it must
   * only stop the *submit*. It used to disable Cancel too, and with `dismissable="false"` taking the
   * X and Escape away and `AppDialog` gating Back on the same flag, a tenant at its limit opened
   * this dialog with no way out but a page reload.
   */
  protected readonly busy = computed(
    () => this.isLoadingProduct() || this.productForm().submitting() || this.upload.active(),
  );

  // ── Options & display ─────────────────────────────────────────────────

  protected readonly selectedMetalType = computed(() => this.draft().metalType);

  protected readonly purityOptions = computed(() =>
    KARAT_OPTIONS.filter((k) => k.metalType === this.selectedMetalType()),
  );
  protected readonly metalTypeOptions = computed(() => getMetalTypeOptions(this.t));
  /** The card being edited is already sold — its state belongs to its sale, not to this form. */
  protected readonly isSoldCard = computed(() => this.editing()?.state === 'Sold');

  /**
   * Every state but Sold, unless the card already is: a piece is sold on a fiş, so the option is only
   * ever shown as the locked value of a card that went out that way.
   */
  protected readonly stateOptions = computed(() =>
    getProductStateOptions(this.t).filter((o) => o.value !== 'Sold' || this.isSoldCard()),
  );
  protected readonly pricingModeOptions = computed(() => getPricingModeOptions(this.t));
  /** Fixed currencies available for FixedCost pricing mode. */
  protected readonly currencyOptions = CURRENCY_OPTIONS;

  protected readonly selectedPricingMode = computed(() => this.draft().pricingMode);

  private readonly selectedPurity = computed(() => this.draft().purity);

  /** Fineness in milyem (e.g. 750 for 18K) — UI display scale only. */
  protected readonly karatFineness = computed(() => {
    const purity = this.selectedPurity();
    return purity ? getKaratFinenessMark(purity) : null;
  });

  protected readonly formulaDisplay = computed(() => {
    const { netWeight, workmanship, purity, profitMargin } = this.draft();
    return { netWeight, workmanship, fineness: this.karatFineness(), karat: purity, profitMargin };
  });

  protected readonly fixedCostFormulaDisplay = computed(() => {
    const { fixedCost, fixedCostCurrency, profitMargin } = this.draft();
    return { fixedCost, currency: fixedCostCurrency, profitMargin };
  });

  // ── User Actions ──────────────────────────────────────────────────────

  /**
   * The category decides the measurement scale, the code prefix and — for a new product — the
   * tenant's defaults for margin and pricing mode. Written from the change event rather than
   * derived, because each of those is a starting point the user may then overrule.
   */
  protected onCategoryChange(categoryId: number | null): void {
    const product = this.productData();
    this.draft.update((m) => {
      const next: ProductFormModel = {
        ...m,
        // A different category means a different scale; going back restores what was stored.
        measurementValue:
          categoryId === (product?.categoryId ?? null) ? (product?.measurementValue ?? null) : null,
        regenerateCode: false,
      };
      if (this.isEditMode() || categoryId === null) return next;
      return {
        ...next,
        profitMargin: this.lookup.getTenantCategoryMargin(categoryId) ?? 0,
        pricingMode: this.lookup.getTenantCategoryDefaultPricingMode(categoryId),
      };
    });
  }

  /** Gold karats and silver finenesses are separate lists, so switching metals can strand one. */
  protected onMetalTypeChange(metalType: MetalType): void {
    const purity = this.draft().purity;
    if (purity && KARAT_OPTIONS.some((k) => k.value === purity && k.metalType === metalType))
      return;
    this.applyPurity(metalType === 'Gold' ? '14K' : '925');
  }

  protected onPurityChange(purity: Karat | null): void {
    if (purity !== null) this.applyPurity(purity);
  }

  /**
   * Cost and workmanship are one number on two scales, so each box writes the other as it is typed.
   * Plain event handlers and not an `effect` that mirrors them: a user edit is not a state change to
   * propagate, and two writable fields chasing each other through effects is the loop Angular warns
   * about — the old form needed a focus flag to break it.
   */
  protected onWorkmanshipInput(workmanship: number | null): void {
    this.draft.update((m) => ({
      ...m,
      workmanship,
      cost: deriveCostFromWorkmanship(workmanship, m.purity),
    }));
  }

  protected onCostInput(cost: number | null): void {
    this.draft.update((m) =>
      cost === null || m.purity === null
        ? { ...m, cost }
        : { ...m, cost, workmanship: deriveWorkmanshipFromCost(cost, m.purity) },
    );
  }

  /** Snaps to the exact derived cost, so a value below the fineness floor visibly comes back up. */
  protected onCostBlur(): void {
    this.draft.update((m) => {
      const snapped = deriveCostFromWorkmanship(m.workmanship, m.purity);
      return snapped === null ? m : { ...m, cost: snapped };
    });
  }

  /** A new product's net weight follows the gross one until the user types their own. */
  protected onGrossWeightInput(grossWeight: number | null): void {
    if (this.isEditMode() || this.productForm.netWeight().dirty()) return;
    this.draft.update((m) => ({ ...m, netWeight: grossWeight }));
  }

  /** The dialog owns the picked images and the upload bar; the form model re-seeds itself. */
  protected onDialogHide(): void {
    this.imageUpload()?.reset();
    this.upload.reset();
  }

  /**
   * A purity picked after a cost was already typed is what turns that cost into a workmanship;
   * otherwise the workmanship stands and the cost follows it onto the new fineness.
   */
  private applyPurity(purity: Karat): void {
    this.draft.update((m) => {
      if (m.workmanship === null && m.cost !== null) {
        const cost = Math.max(getKaratFinenessMark(purity), m.cost);
        return { ...m, purity, cost, workmanship: deriveWorkmanshipFromCost(cost, purity) };
      }
      return { ...m, purity, cost: deriveCostFromWorkmanship(m.workmanship, purity) };
    });
  }

  // ── Save Operations ───────────────────────────────────────────────────

  private buildFormData(isUpdate: boolean): FormData {
    const f = this.draft();
    const fd = new FormData();
    // An absent key binds as null and an empty one as ""; the commands want null, so a blank
    // optional field is left out rather than sent as an empty string.
    const append = (key: string, value: string | number | boolean | null | undefined) => {
      if (value !== null && value !== undefined && value !== '') fd.append(key, String(value));
    };

    if (isUpdate) append('id', this.productId());
    if (isUpdate && f.regenerateCode) {
      fd.append('regenerateCode', 'true');
      // Code field intentionally omitted — backend generates a new sequential code for the updated category.
    } else {
      append('code', f.code);
    }
    append('customBarcode', f.customBarcode);
    append('pricingMode', f.pricingMode);
    append('metalType', f.metalType);

    if (f.pricingMode === 'GramBased') {
      append('purity', getKaratNumericValue(f.purity));
      append('grossWeight', f.grossWeight);
      append('netWeight', f.netWeight);
      append('workmanship', fromMilyem(f.workmanship));
    } else {
      append('fixedCost', f.fixedCost);
      append('fixedCostCurrency', f.fixedCostCurrency);
    }

    append('profitMargin', f.profitMargin);
    append('categoryId', f.categoryId);
    append('storeId', f.storeId);
    append('productName', f.productName);
    append('description', f.description);
    append('state', f.state);
    append('isPublic', f.isPublic);
    if (this.showMeasurement()) {
      append('measurementValue', f.measurementValue);
    }
    if (!isUpdate) append('sourceVaultId', this.sourceVaultId());

    return fd;
  }

  private buildImageOrder(
    allImages: (ProductImageDto | File)[],
    newFiles: File[],
    formData: FormData,
  ): void {
    if (allImages.length === 0) {
      formData.append('DeleteAllImages', 'true');
      return;
    }
    allImages.forEach((item, index) => {
      if ('id' in item && item.id) {
        formData.append(`ImageOrder[${index}]`, `${IMAGE_ORDER_FORMAT.EXISTING_PREFIX}${item.id}`);
      } else if (item instanceof File) {
        const fileIndex = newFiles.indexOf(item);
        if (fileIndex !== -1) {
          formData.append(`ImageOrder[${index}]`, `${IMAGE_ORDER_FORMAT.NEW_PREFIX}${fileIndex}`);
        }
      }
    });
  }
}
