import { DecimalPipe } from '@angular/common';
import { HttpClient, HttpEvent, HttpEventType } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormBuilder,
  FormControl,
  FormsModule,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import {
  API_BASE_URL,
  CategoryMeasurementType,
  DisplayCurrency,
  Karat,
  MetalType,
  PricingMode,
  ProductImageDto,
  ProductsClient,
  ProductState,
  UsageInfoDto,
} from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { InputNumberLocaleDirective } from '@shared/directives/input-number-locale.directive';
import { DialogHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { OverlayBadgeModule } from 'primeng/overlaybadge';
import { ProgressBarModule } from 'primeng/progressbar';
import { ProgressSpinnerModule } from 'primeng/progressspinner';
import { SelectModule } from 'primeng/select';
import { SelectButtonModule } from 'primeng/selectbutton';
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { filter, finalize, Observable, of } from 'rxjs';
import {
  getKaratFinenessMark,
  getProductStateOptions,
  KARAT_OPTIONS,
} from '../product-list/product-helpers';
import { ProductImageUpload } from './product-image-upload/product-image-upload';

function netWeightExceedsGrossWeightValidator(control: AbstractControl): ValidationErrors | null {
  const mode = control.get('pricingMode')?.value as PricingMode | null;
  if (mode !== 'GramBased') return null;
  const gross = control.get('grossWeight')?.value as number | null;
  const net = control.get('netWeight')?.value as number | null;
  if (gross == null || net == null) return null;
  return net > gross ? { netWeightExceedsGrossWeight: true } : null;
}

/** Bridges a reactive form control to a signal (DRY wrapper for the repeated toSignal pattern). */
function controlSignal<T>(control: AbstractControl<T>) {
  return toSignal(control.valueChanges, { initialValue: control.value });
}

// Image order format constants (must match backend)
const IMAGE_ORDER_FORMAT = {
  EXISTING_PREFIX: 'existing:',
  NEW_PREFIX: 'new:',
} as const;

// HttpClient is used directly for multipart/form-data uploads — the NSwag-generated
// ProductsClient does not support [FromForm] + file upload request bodies.
const PRODUCT_API = {
  CREATE: '/api/products',
  UPDATE: (id: number) => `/api/products/${id}`,
} as const;

// Upload state interface for consolidated state management
interface UploadState {
  active: boolean;
  progress: number;
  uploadedBytes: number;
  totalBytes: number;
  startTime: number | null;
  processing: boolean;
}

const UPLOAD_STATE_RESET: UploadState = {
  active: false,
  progress: 0,
  uploadedBytes: 0,
  totalBytes: 0,
  startTime: null,
  processing: false,
};

@Component({
  selector: 'app-product-form-dialog',
  imports: [
    DecimalPipe,
    ReactiveFormsModule,
    FormsModule,
    ButtonModule,
    CardModule,
    FloatLabelModule,
    InputTextModule,
    InputNumberModule,
    InputNumberLocaleDirective,
    OverlayBadgeModule,
    ProgressBarModule,
    ProgressSpinnerModule,
    SelectModule,
    SelectButtonModule,
    TextareaModule,
    CheckboxModule,
    ToastModule,
    TooltipModule,
    FieldErrors,
    DialogModule,
    DialogHeader,
    ProductImageUpload,
    UsageIndicator,
    Message,
  ],
  templateUrl: './product-form-dialog.html',
  styleUrl: './product-form-dialog.css',
})
export class ProductFormDialog {
  imageUpload = viewChild<ProductImageUpload>('imageUpload');
  visible = model.required<boolean>();
  productId = input<number | null>(null);
  productUsage = input<UsageInfoDto | undefined>(undefined);
  saved = output<void>();

  private readonly fb = inject(FormBuilder);
  private readonly api = inject(ProductsClient);
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private readonly messageHelper = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly lookup = inject(LookupData);
  protected readonly t = injectT();
  protected readonly sessionStore = inject(SessionStore);

  readonly isEditMode = computed(() => !!this.productId());
  readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('productForm.editTitle') : this.t('productForm.createTitle'),
  );

  isSaving = signal(false);

  // ── Upload State ──────────────────────────────────────────────────────
  private readonly uploadState = signal<UploadState>(UPLOAD_STATE_RESET);
  private processingInterval: ReturnType<typeof setInterval> | null = null;

  // Derived signals from uploadState
  readonly uploading = computed(() => this.uploadState().active);
  readonly uploadProgress = computed(() => this.uploadState().progress);
  readonly isProcessing = computed(() => this.uploadState().processing);

  readonly uploadSpeed = computed(() => {
    const state = this.uploadState();
    const elapsed = state.startTime ? (Date.now() - state.startTime) / 1000 : 0;
    if (elapsed <= 0) return '';
    const speedMBps = state.uploadedBytes / elapsed / 1024 / 1024;
    return speedMBps > 1 ? `${speedMBps.toFixed(1)} MB/s` : `${(speedMBps * 1024).toFixed(0)} KB/s`;
  });

  readonly uploadPhaseText = computed(() => {
    if (this.isProcessing()) return this.t('productForm.processingImages');
    if (this.uploadProgress() > 0) return this.t('productForm.uploading');
    return '';
  });

  // ── Product Resource ──────────────────────────────────────────────────
  private readonly productResource = rxResource({
    params: () => ({ id: this.productId() }),
    stream: ({ params }) => (params.id ? this.api.getProductById(params.id) : of(null)),
  });

  readonly isLoadingProduct = computed(() => this.productResource.isLoading());
  readonly productData = computed(() =>
    this.productResource.hasValue() ? this.productResource.value() : null,
  );

  // ── Submit Guard ──────────────────────────────────────────────────────
  readonly submitEnabled = computed(() => {
    if (this.isEditMode()) return true;
    const usageData = this.productUsage();
    if (!usageData) return true;
    const limit = usageData.limits.productLimit;
    if (limit == null) return true; // null = unlimited
    return usageData.productCount < limit;
  });

  readonly isFormDisabled = computed(
    () => this.isLoadingProduct() || this.isSaving() || this.uploading() || !this.submitEnabled(),
  );

  // ── Form ──────────────────────────────────────────────────────────────
  readonly productForm = this.fb.group(
    {
      code: [null as string | null, [Validators.maxLength(20), Validators.pattern(/\S/)]],
      customBarcode: [null as string | null, [Validators.maxLength(50)]],
      pricingMode: ['GramBased' as PricingMode, [Validators.required]],
      metalType: ['Gold' as MetalType, [Validators.required]],
      purity: [null as Karat | null, [Validators.required]],
      grossWeight: [
        null as number | null,
        [Validators.required, Validators.min(0.001), Validators.max(99999)],
      ],
      netWeight: [
        null as number | null,
        [Validators.required, Validators.min(0.001), Validators.max(99999)],
      ],
      workmanship: [
        null as number | null,
        [Validators.required, Validators.min(0), Validators.max(999)],
      ],
      fixedCost: [null as number | null, [Validators.min(0.001), Validators.max(9999999.99)]],
      fixedCostCurrency: [null as DisplayCurrency | null],
      categoryId: [null as number | null, [Validators.required, Validators.min(1)]],
      storeId: [null as number | null, [Validators.required, Validators.min(1)]],
      profitMargin: [
        null as number | null,
        [Validators.required, Validators.min(0), Validators.max(10000)],
      ],
      productName: [null as string | null, [Validators.maxLength(200)]],
      description: [null as string | null, [Validators.maxLength(500)]],
      state: ['Draft' as ProductState, [Validators.required]],
      soldPrice: [null as number | null, [Validators.max(9999999.99)]],
      soldCurrencyCode: [null as DisplayCurrency | null],
      isPublic: [false],
      measurementValue: [null as number | null, [Validators.max(999.99)]],
    },
    { validators: netWeightExceedsGrossWeightValidator },
  );

  readonly purityOptions = computed(() =>
    KARAT_OPTIONS.filter((k) => k.metalType === this.selectedMetalType()),
  );

  readonly metalTypeOptions = computed(() => [
    { label: this.t('productForm.metalTypeGold'), value: 'Gold' },
    { label: this.t('productForm.metalTypeSilver'), value: 'Silver' },
  ]);

  readonly stateOptions = computed(() => getProductStateOptions(this.t));

  /** Fixed currencies available for FixedCost pricing mode. */
  readonly currencyOptions: { label: string; value: DisplayCurrency }[] = [
    { label: '\u20ba TRY', value: 'TRY' },
    { label: '$ USD', value: 'USD' },
    { label: '\u20ac EUR', value: 'EUR' },
  ];

  readonly pricingModeOptions = computed(() => [
    { label: this.t('productForm.pricingModeGramBased'), value: 'GramBased' },
    { label: this.t('productForm.pricingModeFixedCost'), value: 'FixedCost' },
  ]);

  readonly selectedPricingMode = controlSignal(this.productForm.controls.pricingMode);
  readonly selectedMetalType = controlSignal(this.productForm.controls.metalType);
  readonly selectedState = controlSignal(this.productForm.controls.state);
  readonly isSold = computed(() => this.selectedState() === 'Sold');

  // ── Measurement ───────────────────────────────────────────────────────
  readonly selectedCategoryMeasurementType = computed<CategoryMeasurementType>(() => {
    const id = this.categoryId();
    const cat = this.lookup.categories().find((c) => c.id === id);
    return cat?.measurementType ?? 'None';
  });

  readonly showMeasurement = computed(() => this.selectedCategoryMeasurementType() !== 'None');

  readonly measurementLabel = computed(() => {
    switch (this.selectedCategoryMeasurementType()) {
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

  readonly categoryMeasurementMin = computed(() => {
    const id = this.categoryId();
    return this.lookup.categories().find((c) => c.id === id)?.measurementMin ?? 0;
  });

  readonly categoryMeasurementMax = computed(() => {
    const id = this.categoryId();
    return this.lookup.categories().find((c) => c.id === id)?.measurementMax ?? 999;
  });

  // ── Form Control Signals ──────────────────────────────────────────────
  private readonly purity = controlSignal(this.productForm.controls.purity);
  private readonly workmanship = controlSignal(this.productForm.controls.workmanship);
  private readonly netWeightValue = controlSignal(this.productForm.controls.netWeight);
  private readonly grossWeightValue = controlSignal(this.productForm.controls.grossWeight);
  private readonly categoryId = controlSignal(this.productForm.controls.categoryId);
  private readonly profitMarginValue = controlSignal(this.productForm.controls.profitMargin);

  // ── Category Code Regeneration State (edit mode) ──────────────────────
  private readonly originalCategoryId = signal<number | null>(null);
  private readonly originalMeasurementValue = signal<number | null>(null);
  readonly categoryCodeChanged = signal(false);
  readonly shouldRegenerateCode = signal(false);
  private readonly fixedCostValue = controlSignal(this.productForm.controls.fixedCost);
  private readonly fixedCostCurrencyValue = controlSignal(
    this.productForm.controls.fixedCostCurrency,
  );
  // ── Computed: Formula & Pricing State ────────────────────────────────
  private readonly defaultStoreId = computed(() => {
    const stores = this.lookup.stores();
    return stores.length === 1 ? stores[0].id : null;
  });

  // Returns fineness in milyem (e.g. 750 for 18K) — UI display scale only.
  readonly karatFineness = computed(() => {
    const purity = this.purity();
    return purity ? getKaratFinenessMark(purity) : null;
  });

  // Cost = Workmanship + Fineness in milyem — never submitted to backend, drives costControl only.
  private readonly computedCost = computed(() => {
    const workmanship = this.workmanship();
    const purity = this.purity();
    return workmanship !== null && purity !== null
      ? workmanship + getKaratFinenessMark(purity)
      : null;
  });

  readonly formulaDisplay = computed(() => ({
    netWeight: this.netWeightValue(),
    workmanship: this.workmanship(),
    fineness: this.karatFineness(),
    karat: this.purity(),
    profitMargin: this.profitMarginValue(),
  }));

  readonly fixedCostFormulaDisplay = computed(() => ({
    fixedCost: this.fixedCostValue(),
    currency: this.fixedCostCurrencyValue(),
    profitMargin: this.profitMarginValue(),
  }));

  // UI-only display field bidirectionally linked with workmanship — never submitted to backend.
  readonly costControl = new FormControl<number | null>(null);
  private isCostFocused = false; // suppresses sync from computedCost while user is actively typing

  constructor() {
    this.destroyRef.onDestroy(() => this.stopProcessingSimulation());
    this.setupPricingModeValidation();
    this.setupStateValidation();
    this.setupMeasurementValidation();
    this.setupCostWorkmanshipSync();
    this.setupAutoFillEffects();
    this.setupFormStateEffects();
  }

  // ── Private: Reactive Setup ───────────────────────────────────────────

  private setupPricingModeValidation(): void {
    this.productForm.controls.pricingMode.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((mode) => {
        const ctrl = this.productForm.controls;
        if (mode === 'FixedCost') {
          ctrl.purity.clearValidators();
          ctrl.grossWeight.clearValidators();
          ctrl.netWeight.clearValidators();
          ctrl.workmanship.clearValidators();
          ctrl.fixedCost.setValidators([
            Validators.required,
            Validators.min(0.001),
            Validators.max(9999999.99),
          ]);
          ctrl.fixedCostCurrency.setValidators([Validators.required]);
          // Clear metal-rate field values so they are not sent to the backend
          ctrl.purity.setValue(null);
          ctrl.grossWeight.setValue(null);
          ctrl.netWeight.setValue(null);
          ctrl.netWeight.markAsPristine(); // allows gross→net auto-fill to resume if user switches back
          ctrl.workmanship.setValue(null);
          this.costControl.setValue(null, { emitEvent: false });
          // Pre-select tenant currency in create mode only; edit mode uses patchFormFromProduct
          if (!this.isEditMode() && !ctrl.fixedCostCurrency.value) {
            ctrl.fixedCostCurrency.setValue(this.lookup.preferredCurrency());
          }
        } else {
          ctrl.purity.setValidators([Validators.required]);
          ctrl.grossWeight.setValidators([
            Validators.required,
            Validators.min(0.001),
            Validators.max(99999),
          ]);
          ctrl.netWeight.setValidators([
            Validators.required,
            Validators.min(0.001),
            Validators.max(99999),
          ]);
          ctrl.workmanship.setValidators([
            Validators.required,
            Validators.min(0),
            Validators.max(999),
          ]);
          ctrl.fixedCost.clearValidators();
          ctrl.fixedCost.setValue(null);
          ctrl.fixedCostCurrency.clearValidators();
          ctrl.fixedCostCurrency.setValue(null);
        }
        [
          ctrl.purity,
          ctrl.grossWeight,
          ctrl.netWeight,
          ctrl.workmanship,
          ctrl.fixedCost,
          ctrl.fixedCostCurrency,
        ].forEach((c) => c.updateValueAndValidity());
      });
  }

  private setupStateValidation(): void {
    this.productForm.controls.state.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((state) => {
        const ctrl = this.productForm.controls;
        if (state === 'Sold') {
          ctrl.soldPrice.setValidators([
            Validators.required,
            Validators.min(0.01),
            Validators.max(9999999.99),
          ]);
          ctrl.soldCurrencyCode.setValidators([Validators.required]);
        } else {
          ctrl.soldPrice.clearValidators();
          ctrl.soldPrice.setValue(null);
          ctrl.soldCurrencyCode.clearValidators();
          ctrl.soldCurrencyCode.setValue(null);
        }
        ctrl.soldPrice.updateValueAndValidity();
        ctrl.soldCurrencyCode.updateValueAndValidity();
      });
  }

  private setupMeasurementValidation(): void {
    // Re-evaluate whenever the selected category (and thus its measurement type / bounds) changes.
    // selectedCategoryMeasurementType is computed from both categoryId and lookup.categories(),
    // so it handles async category load correctly.
    toObservable(this.selectedCategoryMeasurementType)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        const ctrl = this.productForm.controls.measurementValue;
        if (this.showMeasurement()) {
          ctrl.enable();
          ctrl.setValidators([
            Validators.required,
            Validators.min(this.categoryMeasurementMin()),
            Validators.max(this.categoryMeasurementMax()),
          ]);
        } else {
          ctrl.disable();
          ctrl.clearValidators();
        }
        ctrl.updateValueAndValidity({ emitEvent: false });
      });
  }

  private setupCostWorkmanshipSync(): void {
    // Forward: workmanship + purity → costControl (suppressed while user is actively typing).
    toObservable(this.computedCost)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((cost) => {
        if (this.isCostFocused) return;
        const current = this.costControl.value;
        if (cost === null && current !== null) return;
        if (current !== null && cost !== null && +current.toFixed(3) === cost) return;
        this.costControl.setValue(cost, { emitEvent: false });
      });

    // Reverse: costControl → workmanship (user typed cost, back-derive workmanship).
    this.costControl.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((cost) => {
      const purity = this.purity();
      if (cost == null || purity == null) return;
      this.productForm.controls.workmanship.setValue(this.clampWorkmanship(cost, purity));
    });

    // Purity selected after cost was already typed: back-derive workmanship on first purity pick.
    toObservable(this.karatFineness)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((fineness) => {
        if (fineness === null) return;
        const cost = this.costControl.value;
        if (cost === null || this.productForm.controls.workmanship.value !== null) return;
        const effectiveCost = Math.max(fineness, cost);
        this.productForm.controls.workmanship.setValue(
          this.clampWorkmanship(effectiveCost, this.purity()!),
        );
        if (effectiveCost !== cost) this.costControl.setValue(effectiveCost, { emitEvent: false });
      });
  }

  private clampWorkmanship(cost: number, purity: Karat): number {
    return Math.max(0, Math.min(999, Math.round(cost - getKaratFinenessMark(purity))));
  }

  private setupAutoFillEffects(): void {
    this.productForm.controls.metalType.valueChanges
      .pipe(
        filter((m): m is MetalType => m !== null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((metal) => this.ensurePurityCompatibility(metal));

    // Mirror gross → net while net is pristine (patchFormFromProduct marks net dirty, making this a no-op in edit mode).
    toObservable(this.grossWeightValue)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((gw) => {
        if (gw !== null && !this.productForm.controls.netWeight.dirty) {
          this.productForm.controls.netWeight.setValue(gw);
        }
      });

    toObservable(this.defaultStoreId)
      .pipe(
        filter((id) => id !== null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((id) => {
        if (!this.productForm.controls.storeId.value) {
          this.productForm.controls.storeId.setValue(id);
        }
      });

    // Category change: auto-generate code and pre-fill defaults (create mode only — edit preserves stored values).
    // In edit mode: detect category change and show the code regeneration prompt.
    toObservable(this.categoryId)
      .pipe(
        filter((id) => id != null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((categoryId) => {
        if (this.isEditMode()) {
          const origCatId = this.originalCategoryId();
          if (origCatId !== null && categoryId !== origCatId) {
            this.categoryCodeChanged.set(true);
            this.shouldRegenerateCode.set(false);
            // Reset measurement value only when the category actually changes.
            this.productForm.controls.measurementValue.setValue(null);
          } else if (origCatId !== null && categoryId === origCatId) {
            // User reverted to original category — clear both flags and restore original measurement.
            this.categoryCodeChanged.set(false);
            this.shouldRegenerateCode.set(false);
            this.productForm.controls.measurementValue.setValue(this.originalMeasurementValue());
          }
          return;
        }
        this.productForm.controls.profitMargin.setValue(
          this.lookup.getTenantCategoryMargin(categoryId) ?? 0,
        );
        this.productForm.controls.pricingMode.setValue(
          this.lookup.getTenantCategoryDefaultPricingMode(categoryId),
        );
      });
  }

  private ensurePurityCompatibility(metal: MetalType): void {
    if (this.selectedPricingMode() !== 'GramBased') return;
    const purity = this.productForm.controls.purity.value;
    const isCompatible =
      purity && KARAT_OPTIONS.some((k) => k.value === purity && k.metalType === metal);
    if (!isCompatible) {
      this.productForm.controls.purity.setValue(metal === 'Gold' ? '14K' : '925');
    }
  }

  private setupFormStateEffects(): void {
    // Disable while loading in edit mode (costControl is standalone so it needs separate handling).
    toObservable(this.isLoadingProduct)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((isLoading) => {
        if (!this.isEditMode()) return;
        if (isLoading) {
          this.productForm.disable();
          this.costControl.disable();
        } else {
          this.productForm.enable();
          this.costControl.enable();
        }
      });

    // Patch form on data arrival — visible() guard ensures viewChild and form are in the open state.
    toObservable(this.productData)
      .pipe(
        filter((product) => product != null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((product) => {
        if (this.visible()) this.patchFormFromProduct(product);
      });

    toObservable(this.visible)
      .pipe(filter(Boolean), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        if (!this.isEditMode()) {
          if (this.sessionStore.isStockOfficer()) {
            this.productForm.controls.storeId.setValue(this.sessionStore.storeId());
            this.productForm.controls.storeId.disable();
          } else {
            this.productForm.controls.storeId.enable();
            const defaultId = this.defaultStoreId();
            if (defaultId && !this.productForm.controls.storeId.value) {
              this.productForm.controls.storeId.setValue(defaultId);
            }
          }
          return;
        }
        // Edit mode: StockOfficer cannot change the store.
        if (this.sessionStore.isStockOfficer()) {
          this.productForm.controls.storeId.disable();
        }
        if (!this.productResource.isLoading()) {
          this.productResource.reload();
        }
      });

    // Disable code input when user opts to regenerate (edit mode only).
    toObservable(this.shouldRegenerateCode)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((regenerate) => {
        const ctrl = this.productForm.controls.code;
        if (regenerate) {
          ctrl.disable();
        } else {
          ctrl.enable();
        }
      });
  }

  // ── Upload Progress ───────────────────────────────────────────────────

  private updateUploadState(partial: Partial<UploadState>): void {
    this.uploadState.update((state) => ({ ...state, ...partial }));
  }

  private resetUploadState(): void {
    this.uploadState.set(UPLOAD_STATE_RESET);
  }

  // ── Form Initialization & Reset ───────────────────────────────────────

  private patchFormFromProduct(product: NonNullable<ReturnType<typeof this.productData>>): void {
    // Set before patchValue so the categoryId observable fires with origCatId already set,
    // preventing a false positive on the category-changed prompt.
    this.originalCategoryId.set(product.categoryId);
    this.originalMeasurementValue.set(product.measurementValue ?? null);
    this.imageUpload()?.loadExistingImages(product.images ?? []);
    // Patch pricingMode first so the validator configuration runs before the remaining fields are patched.
    this.productForm.controls.pricingMode.setValue(product.pricingMode ?? 'GramBased', {
      emitEvent: true,
    });
    this.productForm.patchValue(
      {
        code: product.code,
        customBarcode: product.customBarcode ?? null,
        metalType: product.metalType ?? 'Gold',
        purity: product.purity ?? null,
        grossWeight: product.grossWeight ?? null,
        netWeight: product.netWeight ?? null,
        workmanship: product.workmanship == null ? null : Math.round(product.workmanship * 1000),
        fixedCost: product.fixedCost ?? null,
        fixedCostCurrency:
          product.pricingMode !== 'FixedCost' && product.fixedCostCurrency == null
            ? this.lookup.preferredCurrency()
            : product.fixedCostCurrency,
        categoryId: product.categoryId,
        storeId: product.storeId,
        profitMargin: product.profitMargin ?? null,
        productName: product.productName ?? null,
        description: product.description ?? null,
        state: product.state,
        soldPrice: product.soldPrice ?? null,
        soldCurrencyCode: product.soldCurrencyCode ?? null,
        isPublic: product.isPublic,
        measurementValue: product.measurementValue ?? null,
      },
      { emitEvent: true },
    );
    // Mark dirty so that gross→net auto-sync ignores this value on subsequent gross changes.
    this.productForm.controls.netWeight.markAsDirty();
    // StockOfficer cannot reassign a product to a different store.
    if (this.sessionStore.isStockOfficer()) {
      this.productForm.controls.storeId.disable();
    }
  }

  onCostFocus(): void {
    this.isCostFocused = true;
  }

  onCostBlur(): void {
    this.isCostFocused = false;
    // Snap to exact computed value so the user sees the clamped result (e.g. cost below fineness snaps up).
    const computedValue = this.computedCost();
    if (computedValue !== null) {
      this.costControl.setValue(computedValue, { emitEvent: false });
    }
  }

  resetForm(): void {
    this.stopProcessingSimulation();
    this.imageUpload()?.reset();
    this.isSaving.set(false);
    this.resetUploadState();
    this.productForm.controls.storeId.enable({ emitEvent: false });
    this.productForm.reset({
      state: 'Draft' as ProductState,
      pricingMode: 'GramBased' as PricingMode,
      metalType: 'Gold' as MetalType,
      isPublic: false,
      fixedCostCurrency: null,
      productName: null,
      description: null,
      measurementValue: null,
    });
    this.costControl.setValue(null, { emitEvent: false });
    this.originalCategoryId.set(null);
    this.originalMeasurementValue.set(null);
    this.categoryCodeChanged.set(false);
    this.shouldRegenerateCode.set(false);
  }

  onDialogHide(): void {
    this.resetForm();
  }

  // ── User Actions ──────────────────────────────────────────────────────

  onSubmit(): void {
    if (this.productForm.invalid) {
      this.productForm.markAllAsTouched();
      return;
    }
    this.isSaving.set(true);
    this.saveProduct(this.isEditMode());
  }

  // ── Save Operations ───────────────────────────────────────────────────

  private saveProduct(isUpdate: boolean): void {
    const formData = this.buildFormData(isUpdate);
    const files = this.imageUpload()?.getSelectedFiles() ?? [];

    if (isUpdate) {
      const allImages = this.imageUpload()?.images() ?? [];
      this.buildImageOrder(allImages, files, formData);
      files.forEach((file: File) => formData.append('NewImages', file));
    } else {
      files.forEach((file: File) => formData.append('Images', file));
    }
    if (files.length > 0) this.startUploadTracking();

    // NOTE: reportProgress is deprecated in Angular v22 in favor of reportUploadProgress /
    // reportDownloadProgress, but the released v22 package does NOT yet implement those options in
    // the XHR backend — it only checks req.reportProgress. Keep reportProgress until Angular ships
    // the full implementation.
    const request$: Observable<HttpEvent<number | null>> = isUpdate
      ? this.http.put<null>(`${this.baseUrl}${PRODUCT_API.UPDATE(this.productId()!)}`, formData, {
          reportProgress: true,
          observe: 'events',
        })
      : this.http.post<number>(`${this.baseUrl}${PRODUCT_API.CREATE}`, formData, {
          reportProgress: true,
          observe: 'events',
        });

    request$
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.isSaving.set(false)),
      )
      .subscribe({
        next: (event) => this.handleUploadEvent(event, isUpdate),
        error: () => this.handleSaveError(),
      });
  }

  private startUploadTracking(): void {
    this.uploadState.set({ ...UPLOAD_STATE_RESET, active: true, startTime: Date.now() });
  }

  private handleUploadEvent(event: HttpEvent<number | null>, isUpdate: boolean): void {
    if (event.type === HttpEventType.UploadProgress) {
      const loaded = event.loaded;
      const total = event.total || event.loaded;
      // Cap at 90% during upload; 90–99% is used for server-side processing simulation.
      const visualPercent = Math.round((loaded / total) * 90);
      this.updateUploadState({ uploadedBytes: loaded, totalBytes: total, progress: visualPercent });
      if (loaded >= total) {
        this.updateUploadState({ processing: true });
        this.startProcessingSimulation();
      }
    } else if (event.type === HttpEventType.Response) {
      this.stopProcessingSimulation();
      this.uploadState.set({ ...UPLOAD_STATE_RESET, progress: 100 });
      this.handleSaveSuccess(isUpdate);
    }
  }

  // Slowly advances from 90% → 99% while the server processes, preventing a frozen bar.
  private startProcessingSimulation(): void {
    if (this.processingInterval) return;
    this.processingInterval = setInterval(() => {
      this.uploadState.update((s) => ({ ...s, progress: s.progress >= 99 ? 99 : s.progress + 1 }));
    }, 1000);
  }

  private stopProcessingSimulation(): void {
    if (this.processingInterval) {
      clearInterval(this.processingInterval);
      this.processingInterval = null;
    }
  }

  private buildFormData(isUpdate: boolean): FormData {
    const f = this.productForm.getRawValue();
    const fd = new FormData();
    const append = (key: string, value: string | number | boolean | null | undefined) => {
      if (value != null) fd.append(key, String(value));
    };

    if (isUpdate) append('id', this.productId());
    if (isUpdate && this.shouldRegenerateCode()) {
      fd.append('regenerateCode', 'true');
      // Code field intentionally omitted — backend generates a new sequential code for the updated category.
    } else {
      append('code', f.code);
    }
    append('customBarcode', f.customBarcode);
    append('pricingMode', f.pricingMode ?? 'GramBased');
    append('metalType', f.metalType);

    if (f.pricingMode === 'GramBased') {
      // Numeric karat (e.g. '8' for '8K') — Enum.TryParse needs numeric, not JsonStringEnumMemberName.
      const opt = f.purity ? KARAT_OPTIONS.find((k) => k.value === f.purity) : undefined;
      if (opt) append('purity', opt.numericValue);
      append('grossWeight', f.grossWeight);
      append('netWeight', f.netWeight);
      append('workmanship', f.workmanship == null ? null : f.workmanship / 1000);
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
    if (f.state === 'Sold') {
      append('soldPrice', f.soldPrice);
      append('soldCurrencyCode', f.soldCurrencyCode);
    }
    append('isPublic', f.isPublic ?? false);
    if (this.showMeasurement()) {
      append('measurementValue', f.measurementValue);
    }

    return fd;
  }

  private handleSaveSuccess(isUpdate: boolean): void {
    this.messageHelper.success(
      isUpdate ? this.t('productForm.updateSuccess') : this.t('productForm.createSuccess'),
    );
    this.visible.set(false);
    this.saved.emit();
  }

  private handleSaveError(): void {
    this.stopProcessingSimulation();
    this.resetUploadState();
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
