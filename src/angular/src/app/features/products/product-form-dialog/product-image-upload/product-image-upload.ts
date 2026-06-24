import { CdkDragDrop, DragDropModule, moveItemInArray } from '@angular/cdk/drag-drop';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { ProductImageDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import {
  compressImageToWebp,
  IMAGE_MAX_FILE_SIZE,
  IMAGE_VALID_TYPES,
} from '@core/utils/image-compression';
import { FileSelectEvent, FileUpload, FileUploadModule } from 'primeng/fileupload';
import { MessageModule } from 'primeng/message';
import { ProductImageCard } from './product-image-card/product-image-card';

const VALIDATION = {
  MAX_FILE_SIZE: IMAGE_MAX_FILE_SIZE,
  VALID_TYPES: IMAGE_VALID_TYPES,
  MAX_COUNT: 5,
} as const;

export interface ImageChangeEvent {
  selectedFiles: File[];
  existingImages: ProductImageDto[];
}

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
  readonly imagesChange = output<ImageChangeEvent>();
  protected readonly t = injectT();

  readonly images = signal<(ProductImageDto | File)[]>([]);
  // True while browser-image-compression is running; blocks adding more files and drives a spinner in the template.
  readonly compressing = signal(false);
  readonly canAddMoreImages = computed(
    () => this.images().length < VALIDATION.MAX_COUNT && !this.loading() && !this.compressing(),
  );

  constructor() {
    this.destroyRef.onDestroy(() => this.cleanup());
  }

  loadExistingImages(existingImages: ProductImageDto[]): void {
    this.images.set([...existingImages].sort((a, b) => a.displayOrder - b.displayOrder));
    this.emitChange();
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
      if (file.size > VALIDATION.MAX_FILE_SIZE) {
        errors.push(this.t('productImages.fileTooLarge', { name: file.name }));
        return false;
      }
      if (!VALIDATION.VALID_TYPES.has(file.type)) {
        errors.push(this.t('productImages.invalidFormat', { name: file.name }));
        return false;
      }
      return true;
    });

    if (errors.length > 0) {
      this.toast.error(errors.join('\n'), this.t('productImages.invalidFiles'));
    }

    const current = this.images();
    const allowedCount = VALIDATION.MAX_COUNT - current.length;

    if (allowedCount <= 0) {
      this.toast.error(
        this.t('productImages.maxAlready', { max: VALIDATION.MAX_COUNT }),
        this.t('productImages.fileLimit'),
      );
      upload.clear();
      return;
    }

    const filesToAdd = validFiles.slice(0, allowedCount);
    if (validFiles.length > allowedCount) {
      this.toast.warn(
        this.t('productImages.maxCountExceeded', { max: VALIDATION.MAX_COUNT }),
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

    this.images.set([...current, ...compressedFiles]);
    upload.files = this.getSelectedFiles();
    this.emitChange();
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
    this.emitChange();
  }

  onAllImagesReorder(event: CdkDragDrop<(ProductImageDto | File)[]>): void {
    const reordered = [...this.images()];
    moveItemInArray(reordered, event.previousIndex, event.currentIndex);
    this.images.set(reordered);
    this.emitChange();
  }

  private emitChange(): void {
    // Single pass to partition the mixed array — avoids two separate filter iterations per emit.
    const selectedFiles: File[] = [];
    const existingImages: ProductImageDto[] = [];
    for (const img of this.images()) {
      if (img instanceof File) selectedFiles.push(img);
      else existingImages.push(img);
    }
    this.imagesChange.emit({ selectedFiles, existingImages });
  }

  private cleanup(): void {
    for (const url of this.previewUrls.values()) {
      URL.revokeObjectURL(url);
    }
    this.previewUrls.clear();
  }
}
