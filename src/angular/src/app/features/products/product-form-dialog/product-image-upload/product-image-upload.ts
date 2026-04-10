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
import { ToastHelper } from '@core/services';
import { FileSelectEvent, FileUpload, FileUploadModule } from 'primeng/fileupload';
import { MessageModule } from 'primeng/message';
import { ProductImageCard } from './product-image-card/product-image-card';

const VALIDATION = {
  MAX_FILE_SIZE: 5 * 1024 * 1024,
  VALID_TYPES: new Set(['image/jpeg', 'image/png', 'image/webp']),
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
export class ProductImageUploadComponent {
  private readonly fileUpload = viewChild.required<FileUpload>('fileUpload');
  private readonly toast = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  private readonly previewUrls = new Map<File, string>();

  readonly isEditMode = input<boolean>(false);
  readonly loading = input<boolean>(false);
  readonly imagesChange = output<ImageChangeEvent>();
  protected readonly t = injectT();

  readonly images = signal<(ProductImageDto | File)[]>([]);
  readonly canAddMoreImages = computed(
    () => this.images().length < VALIDATION.MAX_COUNT && !this.loading(),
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

  onFileSelect(event: FileSelectEvent): void {
    const upload = this.fileUpload();

    // event.files is a FileList (no .filter()) at runtime despite being typed as File[].
    // event.currentFiles is PrimeNG's internal File[] array containing ALL accumulated files.
    // Deduplicate by filtering to files we haven't seen before (not in previewUrls Map).
    const newFiles = event.currentFiles.filter((file) => !this.previewUrls.has(file));

    const errors: string[] = [];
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

    const allowedCount = VALIDATION.MAX_COUNT - this.images().length;

    if (allowedCount <= 0) {
      this.toast.error(
        this.t('productImages.maxAlready', { max: VALIDATION.MAX_COUNT }),
        this.t('productImages.fileLimit'),
      );
      upload.files = this.images().filter((img): img is File => img instanceof File);
      return;
    }

    const filesToAdd = validFiles.slice(0, allowedCount);
    if (validFiles.length > allowedCount) {
      this.toast.warn(
        this.t('productImages.maxCountExceeded', { max: VALIDATION.MAX_COUNT }),
        this.t('productImages.fileLimit'),
      );
    }

    for (const file of filesToAdd) {
      this.previewUrls.set(file, URL.createObjectURL(file));
    }

    const updated = [...this.images(), ...filesToAdd];
    this.images.set(updated);
    upload.files = updated.filter((img): img is File => img instanceof File);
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

    const updated = this.images().filter((img) => img !== item);
    this.images.set(updated);
    this.fileUpload().files = updated.filter((img): img is File => img instanceof File);
    this.emitChange();
  }

  onAllImagesReorder(event: CdkDragDrop<(ProductImageDto | File)[]>): void {
    const reordered = [...this.images()];
    moveItemInArray(reordered, event.previousIndex, event.currentIndex);
    this.images.set(reordered);
    this.emitChange();
  }

  private emitChange(): void {
    const all = this.images();
    this.imagesChange.emit({
      selectedFiles: all.filter((img): img is File => img instanceof File),
      existingImages: all.filter((img): img is ProductImageDto => 'id' in img),
    });
  }

  private cleanup(): void {
    for (const url of this.previewUrls.values()) {
      try {
        URL.revokeObjectURL(url);
      } catch {
        // ignore
      }
    }
    this.previewUrls.clear();
  }
}
