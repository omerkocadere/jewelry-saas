import { InjectionToken } from '@angular/core';

/** How a logo will sit in a board's header. */
export type LogoShape = 'fits' | 'tall' | 'thin';

/**
 * The widest logo the header draws at its full height. The strip is 7vh tall and gives the logo up to 40vw
 * across — ten to one on a 16:9 screen — and eight leaves room for the branch name beside it.
 */
const MAX_WIDTH_PER_HEIGHT = 8;

/**
 * Whether a logo of this size reads in a board's header.
 *
 * <p>The header is a strip: every logo is drawn at the strip's height and its width follows. A logo taller
 * than it is wide comes out a sliver — 512 × 5000 is a few pixels across — and one much wider than
 * {@link MAX_WIDTH_PER_HEIGHT} to one runs out of width first and shrinks to a line. Anything between, square
 * included, fits.</p>
 */
export function logoShape(width: number, height: number): LogoShape {
  if (width < height) return 'tall';
  if (width > height * MAX_WIDTH_PER_HEIGHT) return 'thin';
  return 'fits';
}

/** An image's size in pixels, as it will be drawn — EXIF rotation applied, as the server applies it. */
export interface ImageSize {
  readonly width: number;
  readonly height: number;
}

/**
 * Reads a picked file's size in the browser, or `null` when the browser cannot decode it — the server is
 * then the one to say what is wrong with the file. A token so a spec can hand a size to a component
 * without a real image decoder.
 */
export const READ_IMAGE_SIZE = new InjectionToken<(file: Blob) => Promise<ImageSize | null>>(
  'READ_IMAGE_SIZE',
  {
    providedIn: 'root',
    factory: () => async (file) => {
      try {
        const bitmap = await createImageBitmap(file);
        const size = { width: bitmap.width, height: bitmap.height };
        bitmap.close();
        return size;
      } catch {
        return null;
      }
    },
  },
);
