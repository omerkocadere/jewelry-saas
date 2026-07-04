import imageCompression from 'browser-image-compression';

/** Maximum file size the backend upload endpoint will accept — check originals against this before compression. */
export const IMAGE_MAX_FILE_SIZE = 5 * 1024 * 1024;
/** MIME types accepted by the backend upload endpoint. */
export const IMAGE_VALID_TYPES = new Set(['image/jpeg', 'image/png', 'image/webp']);
/** Product gallery capacity — mirrors the backend's `ImageOptions.MaxImageCount` (which stays authoritative). */
export const IMAGE_MAX_COUNT = 5;

export type ImageValidationError = 'tooLarge' | 'invalidFormat';

/** Checks a file against the backend upload endpoint's own limits before spending time compressing it.
 * Returns `null` when valid. Callers own their own error messaging (batch vs. single-file flows word it differently). */
export function validateImageFile(file: File): ImageValidationError | null {
  if (file.size > IMAGE_MAX_FILE_SIZE) return 'tooLarge';
  if (!IMAGE_VALID_TYPES.has(file.type)) return 'invalidFormat';
  return null;
}

/** Tuning knobs for {@link compressImageToWebp}. */
export interface CompressOptions {
  /**
   * Longest-side cap in pixels. Default 2048, sized for the AI provider (fal.ai FLUX.2 pro edit): it accepts
   * up to 9 MP of reference input and renders at 1–4 MP, so a ~3–4 MP source at 2048px carries full usable
   * detail while staying safely under the 9 MP limit. A larger source (e.g. 4096px ≈ 16 MP) would be rejected
   * by the provider, so this doubles as a safety cap. The backend source variant enforces the same 2048
   * (`WebpEncoding.SourceMaxDimension`).
   */
  maxWidthOrHeight?: number;
  /**
   * WebP quality 0–1. Default 0.9 (Q90): the quality/size sweet spot for jewelry photography — visually
   * indistinguishable from Q95 at a markedly smaller size, while below Q90 compression artifacts start to
   * show on metal/gem highlights. The backend re-encodes sources at this same Q90, so the round-trip is
   * near lossless (a benefit of the shared value, not the reason for it).
   */
  quality?: number;
  /**
   * Upper output-size bound in MB handed to the compressor. Default 5, set deliberately high: real size
   * control comes from resolution + quality above, and a low target would make the library sacrifice quality
   * below Q90 to hit it. This only acts as a safety ceiling for pathologically detailed inputs.
   */
  maxSizeMB?: number;
}

const DEFAULTS: Required<CompressOptions> = {
  maxWidthOrHeight: 2048,
  quality: 0.9,
  maxSizeMB: 5,
};

/**
 * Compresses an image to WebP in the browser (via a WebWorker, so the UI stays responsive) before upload.
 * Single source of truth for client-side image compression — used by both product image upload and AI Studio.
 *
 * Resilient by design: returns the **original** file when compression throws (unusual-format edge cases) or
 * when the compressed result is not smaller (already-optimized inputs). Callers never need their own fallback.
 *
 * The result is always wrapped in `new File(...)` because browser-image-compression can return a bare `Blob`
 * in some environments, and downstream code relies on `instanceof File`.
 */
export async function compressImageToWebp(file: File, options?: CompressOptions): Promise<File> {
  const { maxWidthOrHeight, quality, maxSizeMB } = { ...DEFAULTS, ...options };
  try {
    const blob = await imageCompression(file, {
      maxSizeMB,
      maxWidthOrHeight,
      fileType: 'image/webp',
      initialQuality: quality,
      useWebWorker: true,
    });
    // Skip compression if it didn't help (e.g. an already-optimized small WebP).
    if (blob.size >= file.size) return file;
    return new File([blob], file.name.replace(/\.[^.]+$/, '.webp'), {
      type: 'image/webp',
      lastModified: Date.now(),
    });
  } catch {
    return file;
  }
}
