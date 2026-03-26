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
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import {
  API_BASE_URL,
  DisplayCurrency,
  Karat,
  PricingMode,
  ProductImageDto,
  ProductsClient,
  ProductState,
  UsageInfoDto,
} from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services';
import { SessionStore } from '@core/state/session.store';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { InputNumberLocaleDirective } from '@shared/directives/input-number-locale.directive';
import { DialogHeaderComponent } from '@shared/ui';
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
import { TextareaModule } from 'primeng/textarea';
import { ToastModule } from 'primeng/toast';
import { TooltipModule } from 'primeng/tooltip';
import { filter, finalize, Observable, of } from 'rxjs';
import {
  generateProductCode,
  getKaratFineness,
  getProductStateOptions,
  KARAT_OPTIONS,
} from '../product-list/product-helpers';
import { ProductImageUploadComponent } from './product-image-upload/product-image-upload';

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
    TextareaModule,
    CheckboxModule,
    ToastModule,
    TooltipModule,
    FieldErrors,
    DialogModule,
    DialogHeaderComponent,
    ProductImageUploadComponent,
    UsageIndicator,
    Message,
  ],
  templateUrl: './product-form-dialog.html',
  styleUrl: './product-form-dialog.css',
})
export class ProductFormDialog {
  imageUpload = viewChild<ProductImageUploadComponent>('imageUpload');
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
  protected readonly lookup = inject(LookupDataService);
  protected readonly t = injectT();
  protected readonly sessionStore = inject(SessionStore);

  readonly isEditMode = computed(() => !!this.productId());
  readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('productForm.editTitle') : this.t('productForm.createTitle'),
  );

  isSaving = signal(false);
  isCodeAutoGenerated = signal(true);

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
  readonly productData = computed(() => this.productResource.value());

  // ── Submit Guard ──────────────────────────────────────────────────────
  readonly submitEnabled = computed(() => {
    const usageData = this.productUsage();
    if (this.isEditMode() || !usageData || usageData.limits.maxProducts === -1) return true;
    return usageData.productCount < usageData.limits.maxProducts;
  });

  readonly isFormDisabled = computed(
    () => this.isLoadingProduct() || this.isSaving() || this.uploading() || !this.submitEnabled(),
  );

  // ── Form ──────────────────────────────────────────────────────────────
  readonly productForm = this.fb.group(
    {
      code: [null as string | null, [Validators.required, Validators.maxLength(20)]],
      pricingMode: ['GramBased' as PricingMode, [Validators.required]],
      purity: [null as Karat | null, [Validators.required]],
      grossWeight: [null as number | null, [Validators.required, Validators.min(0.001)]],
      netWeight: [null as number | null, [Validators.required, Validators.min(0.001)]],
      workmanship: [
        null as number | null,
        [Validators.required, Validators.min(0), Validators.max(99.999)],
      ],
      fixedCost: [null as number | null, [Validators.min(0.001)]],
      fixedCostCurrency: [null as DisplayCurrency | null],
      categoryId: [null as number | null, [Validators.required, Validators.min(1)]],
      storeId: [null as number | null, [Validators.required, Validators.min(1)]],
      profitMargin: [
        null as number | null,
        [Validators.required, Validators.min(0), Validators.max(10000)],
      ],
      description: ['', [Validators.maxLength(500)]],
      state: ['Draft' as ProductState, [Validators.required]],
      isPublic: [false],
    },
    { validators: netWeightExceedsGrossWeightValidator },
  );

  readonly purityOptions = [...KARAT_OPTIONS];
  readonly stateOptions = computed(() => getProductStateOptions(this.t));

  /** Fixed currencies available for FixedCost pricing mode. */
  readonly currencyOptions: { label: string; value: DisplayCurrency }[] = [
    { label: '\u20ba TRY', value: 'TRY' },
    { label: '$ USD', value: 'USD' },
    { label: '\u20ac EUR', value: 'EUR' },
  ];

  readonly pricingModeOptions = computed(() => [
    { label: this.t('productForm.pricingModeGramBased'), value: 'GramBased' as PricingMode },
    { label: this.t('productForm.pricingModeFixedCost'), value: 'FixedCost' as PricingMode },
  ]);

  readonly selectedPricingMode = controlSignal(this.productForm.controls.pricingMode);

  // ── Form Control Signals ──────────────────────────────────────────────
  private readonly purity = controlSignal(this.productForm.controls.purity);
  private readonly workmanship = controlSignal(this.productForm.controls.workmanship);
  private readonly netWeightValue = controlSignal(this.productForm.controls.netWeight);
  private readonly grossWeightValue = controlSignal(this.productForm.controls.grossWeight);
  private readonly categoryId = controlSignal(this.productForm.controls.categoryId);
  private readonly profitMarginValue = controlSignal(this.productForm.controls.profitMargin);
  private readonly fixedCostValue = controlSignal(this.productForm.controls.fixedCost);
  private readonly fixedCostCurrencyValue = controlSignal(
    this.productForm.controls.fixedCostCurrency,
  );
  readonly productCode = controlSignal(this.productForm.controls.code);

  // ── Computed: Formula & Pricing State ────────────────────────────────
  private readonly defaultStoreId = computed(() => {
    const stores = this.lookup.stores();
    return stores.length === 1 ? stores[0].id : null;
  });

  readonly karatFineness = computed(() => {
    const purity = this.purity();
    return purity ? getKaratFineness(purity) : null;
  });

  // Cost = Workmanship + Fineness — never submitted to backend, drives costControl only.
  private readonly computedCost = computed(() => {
    const workmanship = this.workmanship();
    const purity = this.purity();
    return workmanship !== null && purity !== null
      ? +(workmanship + getKaratFineness(purity)).toFixed(3)
      : null;
  });

  // Per-field formula values — each field is independently nullable.
  // Used in the template to show individual values as fields are filled in.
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

  // UI-only cost field — bidirectionally linked with workmanship (never submitted to backend).
  readonly costControl = new FormControl<number | null>(null);

  // Tracks whether the user is currently focused on the cost input. While focused,
  // computedCost → costControl direction is suppressed so keystrokes aren't overwritten.
  // On blur, costControl is corrected to the exact computed value (shows user any clamping).
  private isCostFocused = false;

  constructor() {
    this.destroyRef.onDestroy(() => this.stopProcessingSimulation());
    this.setupPricingModeValidation();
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
          ctrl.fixedCost.setValidators([Validators.required, Validators.min(0.001)]);
          ctrl.fixedCostCurrency.setValidators([Validators.required]);
          // Clear metal-rate field values so they are not sent to the backend
          ctrl.purity.setValue(null);
          ctrl.grossWeight.setValue(null);
          ctrl.netWeight.setValue(null);
          ctrl.workmanship.setValue(null);
          this.costControl.setValue(null, { emitEvent: false });
          // Pre-select tenant currency in create mode only; edit mode uses patchFormFromProduct
          if (!this.isEditMode() && !ctrl.fixedCostCurrency.value) {
            ctrl.fixedCostCurrency.setValue(this.sessionStore.tenantCurrency());
          }
        } else {
          ctrl.purity.setValidators([Validators.required]);
          ctrl.grossWeight.setValidators([Validators.required, Validators.min(0.001)]);
          ctrl.netWeight.setValidators([Validators.required, Validators.min(0.001)]);
          ctrl.workmanship.setValidators([
            Validators.required,
            Validators.min(0),
            Validators.max(99.999),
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

  private setupCostWorkmanshipSync(): void {
    // workmanship/purity → costControl.
    // Suppressed while the user is focused on the cost field so keystrokes aren't overwritten.
    // Equality guard (3 dp) eliminates false-positive updates.
    toObservable(this.computedCost)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((cost) => {
        if (this.isCostFocused) return; // user is actively typing — don't interrupt
        const current = this.costControl.value;
        if (cost === null && current !== null) return; // workmanship cleared — preserve typed cost
        if (current !== null && cost !== null && +current.toFixed(3) === cost) return; // already in sync
        this.costControl.setValue(cost, { emitEvent: false });
      });

    // costControl → workmanship (back-derive when user types in cost field directly).
    // Formula: workmanship = cost − fineness.
    // Clamped to [0, 99.999]: workmanship can never be negative (cost < fineness → workmanship = 0),
    // and the validator rejects anything above 99.999. On blur, costControl is corrected to the
    // actual computed value so the user sees the clamped result (e.g. typed 0.3 with 14k → shows 0.585).
    this.costControl.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((cost) => {
      const purity = this.purity();
      if (cost == null || purity == null) return;
      const workmanshipPm = Math.max(
        0, // floor: workmanship cannot be negative — cost below fineness clamps to 0
        Math.min(99.999, +(cost - getKaratFineness(purity)).toFixed(3)), // ceiling: validator max
      );
      this.productForm.controls.workmanship.setValue(workmanshipPm);
    });

    // Cost typed before purity: when purity is selected AFTER cost, back-derive workmanship.
    // Only acts when workmanship is still null (first purity pick, not a change).
    // If the typed cost is below the selected fineness (e.g. cost=0.3 with 14k fineness=0.585),
    // cost is bumped up to fineness so that workmanship stays at its minimum of 0.
    toObservable(this.karatFineness)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((fineness) => {
        if (fineness === null) return;
        const cost = this.costControl.value;
        if (cost === null || this.productForm.controls.workmanship.value !== null) return;
        const clampedCost = Math.max(fineness, cost); // cost cannot be less than fineness
        const workmanshipPm = Math.max(0, Math.min(99.999, +(clampedCost - fineness).toFixed(3)));
        this.productForm.controls.workmanship.setValue(workmanshipPm);
        if (clampedCost !== cost) this.costControl.setValue(clampedCost, { emitEvent: false });
      });
  }

  private setupAutoFillEffects(): void {
    // Gross → net weight while pristine.
    // emitEvent:true so netWeightValue signal stays updated for live formula display.
    // patchFormFromProduct marks netWeight dirty, making this a no-op in edit mode.
    toObservable(this.grossWeightValue)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((gw) => {
        if (gw !== null && !this.productForm.controls.netWeight.dirty) {
          this.productForm.controls.netWeight.setValue(gw, { emitEvent: true });
        }
      });

    // Default store auto-selection when exactly one store exists.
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

    // Category → code auto-generation + profit margin + pricingMode pre-fill (create mode only).
    // In edit mode, profitMargin/pricingMode are intentionally stored values — never overwrite them.
    toObservable(this.categoryId)
      .pipe(
        filter((id) => id != null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((categoryId) => {
        if (this.isCodeAutoGenerated()) {
          const category = this.lookup.getCategoryById(categoryId);
          const newCode = generateProductCode(category?.code ?? 'PRD');
          this.productForm.controls.code.setValue(newCode);
        }
        if (!this.isEditMode()) {
          const tenantMargin = this.lookup.getTenantCategoryMargin(categoryId) ?? 0;
          this.productForm.controls.profitMargin.setValue(tenantMargin, { emitEvent: true });
          const defaultMode = this.lookup.getTenantCategoryDefaultPricingMode(categoryId);
          this.productForm.controls.pricingMode.setValue(defaultMode);
        }
      });
  }

  private setupFormStateEffects(): void {
    // Loading → disable/enable form (edit mode only; costControl is standalone so disable it too).
    toObservable(this.isLoadingProduct)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((isLoading) => {
        if (this.isEditMode() && isLoading) {
          this.productForm.disable();
          this.costControl.disable();
        } else if (this.isEditMode()) {
          this.productForm.enable();
          this.costControl.enable();
        }
      });

    // Product data arrives → patch form when dialog is open.
    // visible() guard ensures imageUpload viewChild and form are in their open state.
    toObservable(this.productData)
      .pipe(
        filter((product) => product != null),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((product) => {
        if (this.visible()) this.patchFormFromProduct(product);
      });

    // Dialog opens → trigger a reload for fresh exchange rates/prices.
    // In create mode: pre-select the default store if there is exactly one.
    toObservable(this.visible)
      .pipe(filter(Boolean), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        if (!this.isEditMode()) {
          const defaultId = this.defaultStoreId();
          if (defaultId && !this.productForm.controls.storeId.value) {
            this.productForm.controls.storeId.setValue(defaultId);
          }
          return;
        }
        // Guard against a params-change fetch already in flight (avoids redundant double request).
        if (!this.productResource.isLoading()) {
          this.productResource.reload();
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
    // isCodeAutoGenerated=false prevents the category effect from overwriting product.code;
    // isEditMode()=true prevents the category effect from overwriting profitMargin/pricingMode.
    this.isCodeAutoGenerated.set(false);
    this.imageUpload()?.loadExistingImages(product.images ?? []);
    // Patch pricingMode first so validator setup runs before the rest of the fields are patched.
    this.productForm.controls.pricingMode.setValue(product.pricingMode ?? 'GramBased', {
      emitEvent: true,
    });
    // Use explicit mapping to avoid Purity3 (NSwag index-signature interface) ↔ Karat union incompatibility.
    this.productForm.patchValue(
      {
        code: product.code,
        purity: product.purity as unknown as Karat | null,
        grossWeight: product.grossWeight ?? null,
        netWeight: product.netWeight ?? null,
        workmanship: product.workmanship ?? null,
        fixedCost: product.fixedCost ?? null,
        fixedCostCurrency:
          product.pricingMode === 'FixedCost'
            ? ((product.fixedCostCurrency as unknown as DisplayCurrency) ??
              this.sessionStore.tenantCurrency())
            : null,
        categoryId: product.categoryId,
        storeId: product.storeId,
        profitMargin: product.profitMargin ?? null,
        description: product.description ?? '',
        state: product.state,
        isPublic: product.isPublic,
      },
      { emitEvent: true },
    );
    // Mark dirty so that gross→net auto-sync ignores this value on subsequent gross changes.
    this.productForm.controls.netWeight.markAsDirty();
  }

  onCostFocus(): void {
    this.isCostFocused = true;
  }

  onCostBlur(): void {
    this.isCostFocused = false;
    // Correct the displayed cost to match the actual clamped/computed value.
    // This ensures the user sees exactly what will be saved (e.g. if they typed
    // a value below fineness it snaps to fineness on leaving the field).
    const computed = this.computedCost();
    if (computed !== null) {
      this.costControl.setValue(computed, { emitEvent: false });
    }
  }

  resetForm(): void {
    this.stopProcessingSimulation();
    this.imageUpload()?.reset();
    this.isSaving.set(false);
    this.resetUploadState();
    this.isCodeAutoGenerated.set(true);
    this.productForm.reset({
      state: 'Draft' as ProductState,
      pricingMode: 'GramBased' as PricingMode,
      isPublic: false,
      fixedCostCurrency: null,
    });
    this.costControl.setValue(null, { emitEvent: false });
  }

  onDialogHide(): void {
    this.resetForm();
  }

  // ── User Actions ──────────────────────────────────────────────────────

  onCodeManuallyChanged(): void {
    this.isCodeAutoGenerated.set(false);
  }

  onRefreshCode(): void {
    const categoryId = this.productForm.controls.categoryId.value;
    const category = categoryId ? this.lookup.getCategoryById(categoryId) : undefined;
    const newCode = generateProductCode(category?.code ?? 'PRD');
    this.productForm.controls.code.setValue(newCode);
    this.isCodeAutoGenerated.set(true);
  }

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
      const allImages = this.imageUpload()?.getAllImagesInOrder() ?? [];
      this.buildImageOrder(allImages, files, formData);
      files.forEach((file: File) => formData.append('NewImages', file));
    } else {
      files.forEach((file: File) => formData.append('Images', file));
    }
    if (files.length > 0) this.startUploadTracking();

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
      const total = event.total ?? event.loaded;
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
    append('code', f.code);
    append('pricingMode', f.pricingMode ?? 'GramBased');

    if (f.pricingMode === 'GramBased') {
      // Numeric karat (e.g. '8' for '8K') — Enum.TryParse needs numeric, not JsonStringEnumMemberName.
      const opt = f.purity ? KARAT_OPTIONS.find((k) => k.value === f.purity) : undefined;
      if (opt) append('purity', opt.numericValue);
      append('grossWeight', f.grossWeight);
      append('netWeight', f.netWeight);
      append('workmanship', f.workmanship);
    } else {
      append('fixedCost', f.fixedCost);
      append('fixedCostCurrency', f.fixedCostCurrency);
    }

    append('profitMargin', f.profitMargin);
    append('categoryId', f.categoryId);
    append('storeId', f.storeId);
    append('description', f.description); // append's != null check lets empty string through (clears on update)
    append('state', f.state);
    append('isPublic', f.isPublic ?? false);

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
    this.messageHelper.error(this.t('productForm.saveError'));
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
