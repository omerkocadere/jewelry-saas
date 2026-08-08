import { CdkDragDrop, DragDropModule, moveItemInArray } from '@angular/cdk/drag-drop';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import type { ProductImageDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import {
  compressImageToWebp,
  IMAGE_MAX_COUNT,
  validateImageFile,
} from '@shared/utils/image-compression';
import { FileSelectEvent, FileUpload, FileUploadModule } from 'primeng/fileupload';
import { MessageModule } from 'primeng/message';
import { ProductImageCard } from './product-image-card/product-image-card';

@Component({
  selector: 'app-product-image-upload',
  imports: [DragDropModule, FileUploadModule, MessageModule, ProductImageCard],
  templateUrl: './product-image-upload.html',
})
export class ProductImageUpload {
  private readonly fileUpload = viewChild.required<FileUpload>('fileUpload');
  private readonly toast = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  private readonly previewUrls = new Map<File, string>();

  readonly isEditMode = input<boolean>(false);
  readonly loading = input<boolean>(false);
  /** The saved images of the product being edited; empty in create mode. */
  readonly existingImages = input<readonly ProductImageDto[]>([]);
  protected readonly t = injectT();

  /**
   * Seeded from {@link existingImages} and writable from there on — the user adds, removes and
   * reorders. A new product arriving reseeds it, which is why this is a `linkedSignal` and not an
   * `effect` writing a plain signal.
   */
  readonly images = linkedSignal<readonly ProductImageDto[], (ProductImageDto | File)[]>({
    source: this.existingImages,
    computation: (existing) => [...existing].sort((a, b) => a.displayOrder - b.displayOrder),
  });
  // True while browser-image-compression is running; blocks adding more files and drives a spinner in the template.
  readonly compressing = signal(false);
  readonly canAddMoreImages = computed(
    () => this.images().length < IMAGE_MAX_COUNT && !this.loading() && !this.compressing(),
  );

  constructor() {
    this.destroyRef.onDestroy(() => this.cleanup());
  }

  reset(): void {
    this.cleanup();
    this.images.set([]);
    this.fileUpload().clear();
  }

  getSelectedFiles(): File[] {
    return this.images().filter((img): img is File => img instanceof File);
  }

  getFilePreviewUrl(file: File): string {
    return this.previewUrls.get(file) ?? '';
  }

  async onFileSelect(event: FileSelectEvent): Promise<void> {
    const upload = this.fileUpload();

    // event.files is a FileList (no .filter()) at runtime despite being typed as File[].
    // event.currentFiles is PrimeNG's internal File[] array containing ALL accumulated files.
    // Deduplicate by filtering to files we haven't seen before (not in previewUrls Map).
    const newFiles = event.currentFiles.filter((file) => !this.previewUrls.has(file));

    const errors: string[] = [];
    // Validate BEFORE compression — reject clearly oversized or wrong-format originals immediately.
    const validFiles = newFiles.filter((file) => {
      const error = validateImageFile(file);
      if (error)
        errors.push(
          this.t(`productImages.${error === 'tooLarge' ? 'fileTooLarge' : 'invalidFormat'}`, {
            name: file.name,
          }),
        );
      return !error;
    });

    if (errors.length > 0) {
      this.toast.error(errors.join('\n'), this.t('productImages.invalidFiles'));
    }

    const allowedCount = IMAGE_MAX_COUNT - this.images().length;
    if (allowedCount <= 0) {
      this.toast.error(
        this.t('productImages.maxAlready', { max: IMAGE_MAX_COUNT }),
        this.t('productImages.fileLimit'),
      );
      upload.clear();
      return;
    }

    const filesToAdd = validFiles.slice(0, allowedCount);
    if (validFiles.length > allowedCount) {
      this.toast.warn(
        this.t('productImages.maxCountExceeded', { max: IMAGE_MAX_COUNT }),
        this.t('productImages.fileLimit'),
      );
    }

    // Compress all selected files in parallel via WebWorker (non-blocking UI).
    // compressImageToWebp falls back to the original file on error — never blocks the upload.
    this.compressing.set(true);
    const compressedFiles = await Promise.all(
      filesToAdd.map((f) => compressImageToWebp(f)),
    ).finally(() => this.compressing.set(false));

    for (const file of compressedFiles) {
      this.previewUrls.set(file, URL.createObjectURL(file));
    }

    // update() (not set()) reads the list at write time, so images removed — or cleared by a dialog
    // reset — while the compression was awaiting are never re-introduced from a stale pre-await snapshot.
    this.images.update((latest) => [...latest, ...compressedFiles]);
    upload.files = this.getSelectedFiles();
  }

  removeImage(item: ProductImageDto | File): void {
    if (item instanceof File) {
      const url = this.previewUrls.get(item);
      if (url) {
        URL.revokeObjectURL(url);
        this.previewUrls.delete(item);
      }
    }

    this.images.set(this.images().filter((img) => img !== item));
    this.fileUpload().files = this.getSelectedFiles();
  }

  onAllImagesReorder(event: CdkDragDrop<(ProductImageDto | File)[]>): void {
    const reordered = [...this.images()];
    moveItemInArray(reordered, event.previousIndex, event.currentIndex);
    this.images.set(reordered);
  }

  private cleanup(): void {
    for (const url of this.previewUrls.values()) {
      URL.revokeObjectURL(url);
    }
    this.previewUrls.clear();
  }
}
