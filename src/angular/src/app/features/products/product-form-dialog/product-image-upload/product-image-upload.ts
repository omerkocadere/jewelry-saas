import { CdkDragDrop, DragDropModule, moveItemInArray } from '@angular/cdk/drag-drop';
import {
  Component,
  computed,
  DestroyRef,
  effect,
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

interface FileWithPreview extends File {
  objectURL?: string;
}

const VALIDATION = {
  MAX_FILE_SIZE: 5 * 1024 * 1024,
  VALID_TYPES: new Set(['image/jpeg', 'image/png', 'image/webp', 'image/jpg']),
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
  private readonly fileUpload = viewChild<FileUpload>('fileUpload');
  private readonly toast = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  private objectUrls: string[] = [];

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
    effect(() => {
      const all = this.images();
      this.imagesChange.emit({
        selectedFiles: all.filter((img): img is File => img instanceof File),
        existingImages: all.filter((img): img is ProductImageDto => 'id' in img),
      });
    });
  }

  loadExistingImages(existingImages: ProductImageDto[]): void {
    this.images.set([...existingImages].sort((a, b) => a.displayOrder - b.displayOrder));
  }

  reset(): void {
    this.cleanup();
    this.images.set([]);
    this.fileUpload()?.clear();
  }

  getSelectedFiles(): File[] {
    return this.images().filter((img): img is File => img instanceof File);
  }

  getAllImagesInOrder(): (ProductImageDto | File)[] {
    return this.images();
  }

  getFilePreviewUrl(file: File): string {
    return (file as FileWithPreview).objectURL ?? '';
  }

  onFileSelect(event: FileSelectEvent): void {
    const upload = this.fileUpload();
    if (!upload) return;

    // event.files contains only the newly selected files from this interaction.
    // upload.files accumulates all files since the last clear() — do NOT use it here
    // or previously added files get processed again, causing duplicates.
    const errors: string[] = [];
    const validFiles = event.files.filter((file) => {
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

    const enriched = filesToAdd.map((file) => {
      const fw = file as FileWithPreview;
      fw.objectURL = URL.createObjectURL(file);
      this.objectUrls.push(fw.objectURL);
      return fw;
    });

    const updated = [...this.images(), ...enriched];
    this.images.set(updated);
    upload.files = updated.filter((img): img is File => img instanceof File);
  }

  removeImage(item: ProductImageDto | File): void {
    if (item instanceof File) {
      const fw = item as FileWithPreview;
      if (fw.objectURL) {
        URL.revokeObjectURL(fw.objectURL);
        this.objectUrls = this.objectUrls.filter((u) => u !== fw.objectURL);
      }
    }

    const updated = this.images().filter((img) => img !== item);
    this.images.set(updated);

    const upload = this.fileUpload();
    if (upload) {
      upload.files = updated.filter((img): img is File => img instanceof File);
    }
  }

  onAllImagesReorder(event: CdkDragDrop<(ProductImageDto | File)[]>): void {
    const reordered = [...this.images()];
    moveItemInArray(reordered, event.previousIndex, event.currentIndex);
    this.images.set(reordered);

    const upload = this.fileUpload();
    if (upload) {
      upload.files = reordered.filter((img): img is File => img instanceof File);
    }
  }

  private cleanup(): void {
    for (const url of this.objectUrls) {
      try {
        URL.revokeObjectURL(url);
      } catch {
        // ignore
      }
    }
    this.objectUrls = [];
  }
}
