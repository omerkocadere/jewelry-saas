import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import {
  compressImageToWebp,
  IMAGE_MAX_FILE_SIZE,
  IMAGE_VALID_TYPES,
} from '@core/utils/image-compression';
import { PageHeader } from '@shared/ui/page-header/page-header';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { FileSelectEvent, FileUploadModule } from 'primeng/fileupload';
import { ImageModule } from 'primeng/image';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';
import { Skeleton } from 'primeng/skeleton';
import { AiStudioStore } from './ai-studio.store';
import { PresetPicker } from './preset-picker/preset-picker';

// Reject oversized originals locally for instant feedback instead of waiting for the server to refuse
// them: the backend hard-rejects anything past this size, so there's no point uploading it. The original
// is checked against the ceiling before compression (compression would otherwise mask a too-large input).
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
  /** True while the selected file is being compressed to WebP — blocks generate and drives a spinner. */
  protected readonly processing = signal(false);

  protected readonly hasEnoughCredits = computed(() => this.store.totalCredits() >= this.variationCount());

  protected readonly canGenerate = computed(
    () =>
      this.selectedFile() != null &&
      this.presetId() != null &&
      this.hasEnoughCredits() &&
      !this.processing() &&
      !this.store.isSubmitting() &&
      !this.store.isPolling(),
  );

  constructor() {
    this.destroyRef.onDestroy(() => this.revokePreview());
  }

  protected async onFileSelect(event: FileSelectEvent): Promise<void> {
    const file = event.currentFiles?.[0];
    if (!file) return;

    // Validate the original before compression — reject oversized/wrong-format input immediately.
    if (file.size > IMAGE_MAX_FILE_SIZE) {
      this.toast.error(this.t('aiStudio.fileTooLarge'));
      return;
    }
    if (!IMAGE_VALID_TYPES.has(file.type)) {
      this.toast.error(this.t('aiStudio.invalidFormat'));
      return;
    }

    // Compress to WebP in the browser before upload. Falls back to the original if compression fails.
    this.processing.set(true);
    let compressed: File;
    try {
      compressed = await compressImageToWebp(file);
    } catch {
      compressed = file;
    } finally {
      this.processing.set(false);
    }

    this.revokePreview();
    this.selectedFile.set(compressed);
    this.previewUrl.set(URL.createObjectURL(compressed));
  }

  protected generate(): void {
    if (!this.canGenerate()) return;
    // submit() owns the full lifecycle (isSubmitting flag + polling chain) — no wiring needed here.
    this.store.submit(this.selectedFile()!, this.presetId()!, this.variationCount()).subscribe();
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
