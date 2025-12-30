import { CdkDragDrop, DragDropModule, moveItemInArray } from '@angular/cdk/drag-drop';
import { CommonModule } from '@angular/common';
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
import { MessageHelper } from '@core/services';
import { FileSelectEvent, FileUpload, FileUploadModule } from 'primeng/fileupload';
import { MessageModule } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { ProductImageCard } from '../product-image-card/product-image-card';

/**
 * Custom type for File with object URL preview
 */
interface FileWithPreview extends File {
  objectURL?: string;
}

/**
 * File validation constants
 */
const IMAGE_VALIDATION = {
  MAX_FILE_SIZE: 5 * 1024 * 1024, // 5MB in bytes
  VALID_TYPES: new Set(['image/jpeg', 'image/png', 'image/webp', 'image/jpg']),
  MAX_COUNT: 5,
} as const;

/**
 * Event emitted when images change (add, remove, reorder)
 */
export interface ImageChangeEvent {
  selectedFiles: File[];
  existingImages: ProductImageDto[];
}

@Component({
  selector: 'app-product-image-upload',
  standalone: true,
  imports: [CommonModule, DragDropModule, FileUploadModule, MessageModule, ProductImageCard, Skeleton],
  templateUrl: './product-image-upload.html',
})
export class ProductImageUploadComponent {
  private readonly fileUpload = viewChild<FileUpload>('fileUpload');

  readonly isEditMode = input<boolean>(false);
  readonly loading = input<boolean>(false);
  readonly showSkeletons = input<boolean>(false);
  readonly skeletonCount = input<number>(0);
  readonly imagesChange = output<ImageChangeEvent>();

  private readonly messageHelper = inject(MessageHelper);
  private readonly destroyRef = inject(DestroyRef);

  // Single source of truth - all images (existing + new) in display order
  readonly images = signal<(ProductImageDto | File)[]>([]);
  readonly canAddMoreImages = computed(
    () => this.images().length < IMAGE_VALIDATION.MAX_COUNT && !this.loading()
  );

  private objectUrls: string[] = [];

  constructor() {
    this.destroyRef.onDestroy(() => this.cleanup());

    effect(() => {
      const allImages = this.images();
      const existingImages = allImages.filter((img): img is ProductImageDto => 'id' in img);
      const selectedFiles = allImages.filter((img): img is File => img instanceof File);

      this.imagesChange.emit({ selectedFiles, existingImages });
    });
  }

  loadExistingImages(existingImages: ProductImageDto[]): void {
    const sorted = [...existingImages].sort((a, b) => a.displayOrder - b.displayOrder);
    this.images.set(sorted);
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
    return (file as FileWithPreview).objectURL || '';
  }

  onFileSelect(event: FileSelectEvent): void {
    const upload = this.fileUpload();
    if (!upload?.files) return;

    const validFiles: File[] = [];
    const errors: string[] = [];

    for (const file of upload.files) {
      if (file.size > IMAGE_VALIDATION.MAX_FILE_SIZE) {
        errors.push(`${file.name}: Dosya boyutu 5MB'dan büyük olamaz`);
        continue;
      }

      if (!IMAGE_VALIDATION.VALID_TYPES.has(file.type)) {
        errors.push(`${file.name}: Sadece JPEG, PNG veya WebP formatında resim yükleyebilirsiniz`);
        continue;
      }

      validFiles.push(file);
    }

    if (errors.length > 0) {
      this.messageHelper.error(errors.join('\n'), 'Geçersiz Dosyalar');
    }

    const totalCount = this.images().length + validFiles.length;

    if (totalCount > IMAGE_VALIDATION.MAX_COUNT) {
      const allowedCount = IMAGE_VALIDATION.MAX_COUNT - this.images().length;

      if (allowedCount > 0) {
        validFiles.splice(allowedCount);
        this.messageHelper.warn(
          `Toplam ${IMAGE_VALIDATION.MAX_COUNT} resimden fazla yükleyemezsiniz. İlk ${allowedCount} resim seçildi.`,
          'Dosya Sınırı'
        );
      } else {
        this.messageHelper.error(
          `Zaten ${IMAGE_VALIDATION.MAX_COUNT} resim yüklenmiş. Yeni resim eklemek için önce mevcut resimleri silin.`,
          'Dosya Sınırı'
        );
        upload.files = [];
        return;
      }
    }

    const filesWithPreview = validFiles.map((file) => {
      const fileWithPreview = file as FileWithPreview;
      fileWithPreview.objectURL = URL.createObjectURL(file);
      this.objectUrls.push(fileWithPreview.objectURL);
      return fileWithPreview;
    });

    this.images.set([...this.images(), ...filesWithPreview]);
    upload.files = filesWithPreview;
  }

  removeImage(item: ProductImageDto | File): void {
    if (item instanceof File) {
      const fileWithPreview = item as FileWithPreview;
      if (fileWithPreview?.objectURL) {
        URL.revokeObjectURL(fileWithPreview.objectURL);
        this.objectUrls = this.objectUrls.filter((url) => url !== fileWithPreview.objectURL);
      }
    }

    const updated = this.images().filter((img) => img !== item);
    this.images.set(updated);

    const upload = this.fileUpload();
    if (upload) {
      upload.files = updated.filter((img): img is File => img instanceof File);
    }
  }

  onAllImagesReorder(event: CdkDragDrop<any[]>): void {
    const allImages = [...this.images()];
    moveItemInArray(allImages, event.previousIndex, event.currentIndex);
    this.images.set(allImages);

    const upload = this.fileUpload();
    if (upload) {
      upload.files = allImages.filter((img): img is File => img instanceof File);
    }
  }

  private cleanup(): void {
    this.objectUrls.forEach((url) => {
      try {
        URL.revokeObjectURL(url);
      } catch (e) {
        console.warn('Failed to revoke object URL:', url, e);
      }
    });
    this.objectUrls = [];
  }
}
