import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, input, model, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import {
  API_BASE_URL,
  GenerateProductLabelsPdfCommand,
  GenerateProductLabelsZplCommand,
  LabelSheetSize,
  LabelType,
  SettingsClient,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services/toast.helper';
import { ZebraPrintService } from '@core/services/zebra-print.service';
import { SessionStore } from '@core/state';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { filter } from 'rxjs';

@Component({
  selector: 'app-product-label-dialog',
  templateUrl: './product-label-dialog.html',
  imports: [FormsModule, DialogModule, ButtonModule, SelectModule, InputNumberModule, MessageModule],
})
export class ProductLabelDialog {
  readonly visible = model<boolean>(false);
  readonly productIds = input.required<number[]>();

  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);
  private readonly document = inject(DOCUMENT);
  private readonly settingsClient = inject(SettingsClient);
  private readonly toastHelper = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  readonly zebraPrint = inject(ZebraPrintService);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  readonly selectedLabelType = signal<LabelType>('Flag');
  readonly selectedSheetSize = signal<LabelSheetSize | null>(null);
  readonly actionInProgress = signal(false);
  readonly savingDefaults = signal(false);
  readonly printCount = signal(1);

  readonly isRfidMode = computed(() => this.selectedLabelType() === 'Rfid');

  private readonly labelDefaultsResource = rxResource({
    stream: () => this.settingsClient.getSettings(),
  });
  readonly labelDefaultsLoading = computed(() => this.labelDefaultsResource.isLoading());
  readonly labelDefaults = computed(() =>
    this.labelDefaultsResource.hasValue() ? this.labelDefaultsResource.value() : null,
  );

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

    this.http
      .post(`${this.baseUrl}/api/Products/labels`, body, {
        responseType: 'blob',
        headers: { 'Content-Type': 'application/json', Accept: 'application/pdf' },
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          const url = URL.createObjectURL(blob);
          const a = this.document.createElement('a');
          a.href = url;
          a.download = `etiketler-${new Date().toISOString().slice(0, 10)}.pdf`;
          this.document.body.appendChild(a);
          a.click();
          a.remove();
          setTimeout(() => URL.revokeObjectURL(url), 1000);
          this.actionInProgress.set(false);
          this.visible.set(false);
        },
        error: () => this.actionInProgress.set(false),
      });
  }

  sendToPrinter(): void {
    const ids = this.productIds();
    if (!ids.length) return;

    this.actionInProgress.set(true);
    const command: GenerateProductLabelsZplCommand = { productIds: ids, printCount: this.printCount() };

    this.http
      .post(`${this.baseUrl}/api/Products/labels/zpl`, command, {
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
    if (this.savingDefaults() || this.labelDefaultsResource.isLoading()) return;
    this.savingDefaults.set(true);
    const savedType = this.selectedLabelType();
    const savedSize = this.selectedSheetSize();
    this.settingsClient
      .updateLabelDefaults({ defaultLabelType: savedType, defaultLabelSheetSize: savedSize })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.toastHelper.success(this.t('labels.defaultsSaved'));
          if (this.labelDefaultsResource.hasValue()) {
            this.labelDefaultsResource.value.update((s) => ({
              ...s!,
              defaultLabelType: savedType,
              defaultLabelSheetSize: savedSize,
            }));
          }
          this.savingDefaults.set(false);
        },
        error: () => this.savingDefaults.set(false),
      });
  }
}
