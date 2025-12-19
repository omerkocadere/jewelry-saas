import { DestroyRef, signal, computed, Signal } from '@angular/core';
import { FileSelectEvent, FileUpload } from 'primeng/fileupload';
import { CdkDragDrop, moveItemInArray } from '@angular/cdk/drag-drop';
import { ProductImageDto } from '@core/api/api-client';
import { MessageHelper } from '@core/services';

/**
 * Custom type for File with object URL preview
 */
export interface FileWithPreview extends File {
  objectURL?: string;
}

/**
 * File validation constants
 */
export const IMAGE_VALIDATION = {
  MAX_FILE_SIZE: 3 * 1024 * 1024, // 3MB in bytes
  VALID_TYPES: new Set(['image/jpeg', 'image/png', 'image/webp', 'image/jpg']),
  MAX_COUNT: 5,
} as const;

/**
 * ProductImageManager
 *
 * Manages product images with the following responsibilities:
 * - File selection and validation (size, type, count)
 * - ObjectURL lifecycle management (prevents memory leaks)
 * - Image reordering (drag & drop)
 * - Combining existing images with new uploads
 *
 * Design Principles:
 * - Single Responsibility: Only handles image management
 * - Composition over Inheritance: Used as a component member
 * - Encapsulation: Private helpers, public interface
 * - Memory Safety: Automatic cleanup of blob URLs
 *
 * @example
 * ```typescript
 * class ProductFormDialog {
 *   imageManager = new ProductImageManager(this.messageHelper, this.destroyRef);
 *
 *   onFileSelect(event: FileSelectEvent) {
 *     this.imageManager.handleFileSelect(event, this.fileUpload(), this.isEditMode());
 *   }
 * }
 * ```
 */
export class ProductImageManager {
  // State: Reactive signals for Angular's change detection
  readonly selectedFiles = signal<File[]>([]);
  readonly existingImages = signal<ProductImageDto[]>([]);

  // Computed: Derived state - automatically updates when dependencies change
  readonly canAddMoreImages = computed(() => {
    const existingCount = this.existingImages().length;
    const newCount = this.selectedFiles().length;
    return existingCount + newCount < IMAGE_VALIDATION.MAX_COUNT;
  });

  // Private: Track blob URLs for cleanup
  private objectUrls: string[] = [];

  constructor(private messageHelper: MessageHelper, destroyRef: DestroyRef) {
    // Register cleanup on component destroy - prevents memory leaks
    destroyRef.onDestroy(() => this.cleanup());
  }

  /**
   * Handles file selection with comprehensive validation
   *
   * Validates:
   * - File size (MAX_FILE_SIZE)
   * - File type (VALID_TYPES)
   * - Total count (existing + new <= MAX_COUNT)
   *
   * Creates objectURLs for preview and tracks them for cleanup
   */
  handleFileSelect(
    event: FileSelectEvent,
    upload: FileUpload | undefined,
    isEditMode: boolean
  ): void {
    if (!upload?.files) return;

    const validFiles: File[] = [];
    const errors: string[] = [];

    // Validate each file
    for (const file of upload.files) {
      // Check file size
      if (file.size > IMAGE_VALIDATION.MAX_FILE_SIZE) {
        errors.push(`${file.name}: Dosya boyutu 3MB'dan büyük olamaz`);
        continue;
      }

      // Check file type (O(1) lookup with Set)
      if (!IMAGE_VALIDATION.VALID_TYPES.has(file.type)) {
        errors.push(`${file.name}: Sadece JPEG, PNG veya WebP formatında resim yükleyebilirsiniz`);
        continue;
      }

      validFiles.push(file);
    }

    // Show validation errors if any
    if (errors.length > 0) {
      this.messageHelper.error(errors.join('\n'), 'Geçersiz Dosyalar');
    }

    // Check total count (existing + new)
    const existingCount = isEditMode ? this.existingImages().length : 0;
    const totalCount = existingCount + validFiles.length;

    if (totalCount > IMAGE_VALIDATION.MAX_COUNT) {
      const allowedCount = IMAGE_VALIDATION.MAX_COUNT - existingCount;

      if (allowedCount > 0) {
        // Take only allowed count
        validFiles.splice(allowedCount);
        this.messageHelper.warn(
          `Toplam ${IMAGE_VALIDATION.MAX_COUNT} resimden fazla yükleyemezsiniz. İlk ${allowedCount} resim seçildi.`,
          'Dosya Sınırı'
        );
      } else {
        // Already at max, don't allow any more
        this.messageHelper.error(
          `Zaten ${IMAGE_VALIDATION.MAX_COUNT} resim yüklenmiş. Yeni resim eklemek için önce mevcut resimleri silin.`,
          'Dosya Sınırı'
        );
        upload.files = [];
        return;
      }
    }

    // Create object URLs for preview
    const filesWithPreview = validFiles.map((file) => {
      const fileWithPreview = file as FileWithPreview;
      fileWithPreview.objectURL = URL.createObjectURL(file);
      this.objectUrls.push(fileWithPreview.objectURL);
      return fileWithPreview;
    });

    // Update state
    this.selectedFiles.set(filesWithPreview);
    upload.files = filesWithPreview;
  }

  /**
   * Removes a newly uploaded image by index
   * Used in CREATE mode and EDIT mode for new uploads
   */
  removeNewImage(index: number, upload: FileUpload | undefined): void {
    const files = this.selectedFiles();
    const fileToRemove = files[index];
    if (fileToRemove) {
      this.removeFileFromSelection(fileToRemove, upload);
    }
  }

  /**
   * Removes an existing image from the database
   * Used in EDIT mode only for images that are already saved
   * The image will be deleted when the form is submitted
   */
  removeExistingImage(imageId: number): void {
    const updated = this.existingImages().filter((img) => img.id !== imageId);
    this.existingImages.set(updated);
  }

  /**
   * Removes a file from the combined image list in EDIT mode
   * Only handles newly uploaded files (File instances), not existing images
   */
  removeUploadedFile(item: ProductImageDto | File, upload: FileUpload | undefined): void {
    if (item instanceof File) {
      this.removeFileFromSelection(item, upload);
    }
  }

  /**
   * Drag & Drop handler for new files (create mode)
   */
  handleNewImagesReorder(event: CdkDragDrop<File[]>, upload: FileUpload | undefined): void {
    const files = [...this.selectedFiles()];
    moveItemInArray(files, event.previousIndex, event.currentIndex);
    this.selectedFiles.set(files);

    // Update FileUpload component
    if (upload) {
      upload.files = files;
    }
  }

  /**
   * Drag & Drop handler for all images (edit mode)
   * Handles both existing images and new uploads
   */
  handleAllImagesReorder(event: CdkDragDrop<any[]>): void {
    const allItems = [...this.getCombinedImageList()];
    moveItemInArray(allItems, event.previousIndex, event.currentIndex);

    // Separate existing images (ProductImageDto) from new files (File)
    const existingItems = allItems.filter((item) => 'id' in item) as ProductImageDto[];
    const newItems = allItems.filter((item) => item instanceof File) as File[];

    // Update DisplayOrder based on new positions
    existingItems.forEach((img, index) => {
      img.displayOrder = index + 1;
    });

    this.existingImages.set(existingItems);
    this.selectedFiles.set(newItems);
  }

  /**
   * Returns combined list of existing images and newly selected files
   * Used for displaying all images in edit mode
   */
  getCombinedImageList(): (ProductImageDto | FileWithPreview)[] {
    return [...this.existingImages(), ...this.selectedFiles()];
  }

  /**
   * Gets the preview URL for a file
   * Returns the objectURL created during file selection
   */
  getFilePreviewUrl(file: File): string {
    return (file as FileWithPreview).objectURL || '';
  }

  /**
   * Loads existing images into the manager
   * Called when editing a product
   */
  loadExistingImages(images: ProductImageDto[]): void {
    const sortedImages = [...images].sort((a, b) => a.displayOrder - b.displayOrder);
    this.existingImages.set(sortedImages);
  }

  /**
   * Resets the image manager state
   * Called when modal closes or form is reset
   */
  reset(upload: FileUpload | undefined): void {
    // Cleanup object URLs first
    this.cleanup();

    // Reset signals
    this.selectedFiles.set([]);
    this.existingImages.set([]);

    // Clear FileUpload component
    if (upload) {
      upload.clear();
    }
  }

  /**
   * Gets selected files for form submission
   */
  getSelectedFiles(): File[] {
    return this.selectedFiles();
  }

  /**
   * Gets existing images with their final order
   */
  getExistingImages(): ProductImageDto[] {
    return this.existingImages();
  }

  // Private helpers

  /**
   * Private helper: Removes a file from selectedFiles and cleans up its objectURL
   * Prevents memory leaks by revoking blob URLs immediately
   */
  private removeFileFromSelection(file: File, upload: FileUpload | undefined): void {
    const fileWithPreview = file as FileWithPreview;

    // Cleanup object URL if it exists
    if (fileWithPreview?.objectURL) {
      URL.revokeObjectURL(fileWithPreview.objectURL);
      this.objectUrls = this.objectUrls.filter((url: string) => url !== fileWithPreview.objectURL);
    }

    // Remove from selectedFiles
    const files = this.selectedFiles().filter((f) => f !== file);
    this.selectedFiles.set(files);

    // Update FileUpload component
    if (upload) {
      upload.files = files;
    }
  }

  /**
   * Cleanup all object URLs to prevent memory leaks
   * Called on component destroy and reset
   */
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
