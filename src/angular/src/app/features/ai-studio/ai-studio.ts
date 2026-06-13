import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { PageHeader } from '@shared/ui/page-header/page-header';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { FileSelectEvent, FileUploadModule } from 'primeng/fileupload';
import { ImageModule } from 'primeng/image';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';
import { Skeleton } from 'primeng/skeleton';
import { finalize } from 'rxjs';
import { AiStudioStore } from './ai-studio.store';
import { PresetPicker } from './preset-picker/preset-picker';

const MAX_FILE_SIZE = 10 * 1024 * 1024;
const VALID_TYPES = new Set(['image/jpeg', 'image/png', 'image/webp']);
const VARIATION_OPTIONS = [1, 2, 3, 4];

/**
 * AI Studio "create & view" page: upload one product photo, pick a render style (preset), choose how many
 * variations (1–4, 1 credit each), generate, and watch the job progress to its rendered variations.
 * Library management, downloads in multiple formats, and product-linking arrive in a later slice (S4).
 */
@Component({
  selector: 'app-ai-studio',
  imports: [
    RouterLink,
    DecimalPipe,
    PageHeader,
    ButtonModule,
    Card,
    FileUploadModule,
    ImageModule,
    Message,
    ProgressBar,
    Skeleton,
    PresetPicker,
  ],
  providers: [AiStudioStore],
  templateUrl: './ai-studio.html',
})
export class AiStudio {
  protected readonly store = inject(AiStudioStore);
  private readonly toast = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  protected readonly variationOptions = VARIATION_OPTIONS;

  protected readonly selectedFile = signal<File | null>(null);
  protected readonly previewUrl = signal<string | null>(null);
  protected readonly presetId = signal<number | null>(null);
  protected readonly variationCount = signal(1);

  /** 1 credit per variation. */
  protected readonly cost = computed(() => this.variationCount());
  protected readonly hasEnoughCredits = computed(() => this.store.totalCredits() >= this.cost());

  protected readonly canGenerate = computed(
    () =>
      this.selectedFile() != null &&
      this.presetId() != null &&
      this.hasEnoughCredits() &&
      !this.store.isSubmitting() &&
      !this.store.isPolling(),
  );

  constructor() {
    this.destroyRef.onDestroy(() => this.revokePreview());
  }

  protected onFileSelect(event: FileSelectEvent): void {
    const file = event.currentFiles?.[0];
    if (!file) return;

    if (file.size > MAX_FILE_SIZE) {
      this.toast.error(this.t('aiStudio.fileTooLarge'));
      return;
    }
    if (!VALID_TYPES.has(file.type)) {
      this.toast.error(this.t('aiStudio.invalidFormat'));
      return;
    }

    this.revokePreview();
    this.selectedFile.set(file);
    this.previewUrl.set(URL.createObjectURL(file));
  }

  protected generate(): void {
    const file = this.selectedFile();
    const presetId = this.presetId();
    if (file == null || presetId == null || !this.canGenerate()) return;

    this.store
      .submit(file, presetId, this.variationCount())
      .pipe(finalize(() => this.store.isSubmitting.set(false)))
      .subscribe({
        next: (jobId) => this.store.startPolling(jobId),
      });
  }

  /** Clears the finished job and the chosen source so the user can render another. */
  protected startOver(): void {
    this.store.reset();
    this.revokePreview();
    this.selectedFile.set(null);
    this.previewUrl.set(null);
  }

  private revokePreview(): void {
    const url = this.previewUrl();
    if (url) URL.revokeObjectURL(url);
  }
}
