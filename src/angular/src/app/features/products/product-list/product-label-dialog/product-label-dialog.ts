import { HttpClient } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  LOCALE_ID,
  model,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { maxError, minError } from '@angular/forms/signals';
import type {
  GenerateProductLabelsPdfCommand,
  GenerateProductLabelsZplCommand,
  LabelSheetSize,
  LabelType,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { ZebraPrint } from '@core/hardware';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { ValidationMessage } from '@shared/forms/validation-message';
import { AppDialog } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { filter } from 'rxjs';

/** How many copies of each label one send may print — `GenerateProductLabelsZplCommandValidator`'s own. */
const MIN_PRINT_COUNT = 1;
const MAX_PRINT_COUNT = 5;

@Component({
  selector: 'app-product-label-dialog',
  templateUrl: './product-label-dialog.html',
  imports: [
    AppDialog,
    FormsModule,
    ButtonDirective,
    SelectModule,
    InputNumberModule,
    MessageModule,
  ],
})
export class ProductLabelDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model<boolean>(false);
  readonly productIds = input.required<number[]>();

  private readonly http = inject(HttpClient);
  private readonly productsClient = inject(ProductsService);
  private readonly settingsClient = inject(SettingsService);
  private readonly lookupData = inject(LookupData);
  private readonly toastHelper = inject(ToastHelper);
  private readonly fileDownload = inject(FileDownloadHelper);
  private readonly destroyRef = inject(DestroyRef);
  private readonly validation = inject(ValidationMessage);
  readonly zebraPrint = inject(ZebraPrint);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  readonly selectedLabelType = signal<LabelType>('Flag');
  readonly selectedSheetSize = signal<LabelSheetSize | null>(null);
  readonly actionInProgress = signal(false);
  readonly savingDefaults = signal(false);
  readonly printCount = signal(1);

  /**
   * Why the copies in the box are not printed — the bound crossed, in the sentence a form's own bound
   * uses — or null. An emptied box crosses neither.
   *
   * <p><b>Refused here, never moved by the box.</b> The box used to be told `[min]="1"` and
   * `[max]="5"`, and PrimeNG's number box enforces a bound by moving the figure: as focus left it a
   * typed 50 became 5 and a typed 0 became 1, and that many labels went to the printer. The box is
   * now told only `[min]="0"`; a figure outside 1–5 stays in it as typed, this says so under it, and
   * {@link sendToPrinter} sends nothing.</p>
   */
  protected readonly printCountRefusal = computed(() => {
    const count: number | null = this.printCount();
    if (count === null) return null;

    const label = this.t('labels.printCount');
    if (count < MIN_PRINT_COUNT) return this.validation.resolve(minError(MIN_PRINT_COUNT), label);
    if (count > MAX_PRINT_COUNT) return this.validation.resolve(maxError(MAX_PRINT_COUNT), label);

    return null;
  });

  readonly isRfidMode = computed(() => this.selectedLabelType() === 'Rfid');

  // Label defaults live on the tenant settings row, which LookupData already loads once per
  // session — this used to fetch the same `/api/Settings` a second time on every products page.
  readonly labelDefaultsLoading = this.lookupData.tenantSettingsLoading;
  readonly labelDefaults = this.lookupData.tenantSettings;

  readonly labelTypeOptions = computed<{ label: string; value: LabelType }[]>(() => [
    { label: this.t('labels.typeFlag'), value: 'Flag' },
    { label: this.t('labels.typeRfid'), value: 'Rfid' },
  ]);

  readonly sheetSizeOptions = computed<{ label: string; value: LabelSheetSize | null }[]>(() => [
    { label: this.t('labels.sheetThermal'), value: null },
    { label: 'A4', value: 'A4' },
    { label: 'A5', value: 'A5' },
    { label: 'Letter', value: 'Letter' },
  ]);

  constructor() {
    toObservable(this.visible)
      .pipe(filter(Boolean), takeUntilDestroyed())
      .subscribe(() => {
        const defaults = this.labelDefaults();
        this.selectedLabelType.set(defaults?.defaultLabelType ?? 'Flag');
        this.selectedSheetSize.set(defaults?.defaultLabelSheetSize ?? null);
        // detect() sets status='checking' synchronously before its first await, so the
        // Send button shows a loading spinner immediately — no 3s freeze blocking dialog open.
        void this.zebraPrint.detect();
      });
  }

  onHide(): void {
    this.zebraPrint.reset();
    this.printCount.set(1);
  }

  downloadPdf(): void {
    const ids = this.productIds();
    if (!ids.length) return;

    this.actionInProgress.set(true);
    const body: GenerateProductLabelsPdfCommand = {
      productIds: ids,
      labelType: this.selectedLabelType(),
      sheetSize: this.selectedSheetSize(),
    };

    // The generated method declares `responseType: 'blob'`, so what arrives is a real `Blob`;
    // the auth cookie rides along via the global credentials interceptor.
    this.productsClient
      .generateLabels(body)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          this.fileDownload.saveAs(blob, `etiketler-${new Date().toISOString().slice(0, 10)}.pdf`);
          this.actionInProgress.set(false);
          this.visible.set(false);
        },
        error: () => this.actionInProgress.set(false),
      });
  }

  sendToPrinter(): void {
    const ids = this.productIds();
    if (!ids.length) return;

    // Said under the box: a count the printer may not be sent is not turned into one it may.
    if (this.printCountRefusal() !== null) return;

    this.actionInProgress.set(true);
    const command: GenerateProductLabelsZplCommand = {
      productIds: ids,
      printCount: this.printCount(),
    };

    // Raw HttpClient, not the generated `generateZplLabels`: Orval only special-cases
    // `responseType: 'blob'` for binary schemas, so its version of this call would try to
    // JSON-parse the raw ZPL text body and fail. `apiBaseUrlInterceptor` still prepends the
    // origin in dev, same as every generated call — no manual base URL needed.
    this.http
      .post(`/api/Products/labels/zpl`, command, {
        responseType: 'text',
        headers: { 'Content-Type': 'application/json', Accept: 'application/zpl' },
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: async (zpl) => {
          try {
            await this.zebraPrint.sendZpl(zpl);
            this.toastHelper.success(this.t('labels.printerSendSuccess', { count: ids.length }));
            this.visible.set(false);
          } catch {
            this.toastHelper.error(this.t('labels.printerSendError'));
          } finally {
            this.actionInProgress.set(false);
          }
        },
        error: (err) => {
          console.error(err);
          this.toastHelper.error(this.t('labels.printerSendError'));
          this.actionInProgress.set(false);
        },
      });
  }

  saveAsDefault(): void {
    if (this.savingDefaults() || this.labelDefaultsLoading()) return;
    this.savingDefaults.set(true);
    const savedType = this.selectedLabelType();
    const savedSize = this.selectedSheetSize();
    this.settingsClient
      .updateLabelDefaults({ defaultLabelType: savedType, defaultLabelSheetSize: savedSize })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.toastHelper.success(this.t('labels.defaultsSaved'));
          this.lookupData.patchTenantSettings({
            defaultLabelType: savedType,
            defaultLabelSheetSize: savedSize,
          });
          this.savingDefaults.set(false);
        },
        error: () => this.savingDefaults.set(false),
      });
  }
}
