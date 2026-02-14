import { Component, input } from '@angular/core';
import { PrimeNGDecorativeLineSeverity } from '@shared/types/primeng.types';

/**
 * Decorative gradient top line for cards and dialogs.
 * Creates a visual accent at the top of containers.
 *
 * @example
 * ```html
 * <!-- Default amber/gold gradient -->
 * <app-decorative-line />
 *
 * <!-- Custom color variants -->
 * <app-decorative-line color="error" />
 * <app-decorative-line color="success" />
 * ```
 */
@Component({
  selector: 'app-decorative-line',
  template: `
    @switch (color()) {
      @case ('error') {
        <div
          class="absolute top-0 left-0 w-full h-1 bg-linear-to-r from-red-600 via-red-400 to-red-600"
        ></div>
      }
      @case ('warn') {
        <div
          class="absolute top-0 left-0 w-full h-1 bg-linear-to-r from-yellow-600 via-yellow-400 to-yellow-600"
        ></div>
      }
      @case ('info') {
        <div
          class="absolute top-0 left-0 w-full h-1 bg-linear-to-r from-blue-600 via-blue-400 to-blue-600"
        ></div>
      }
      @case ('success') {
        <div
          class="absolute top-0 left-0 w-full h-1 bg-linear-to-r from-green-600 via-green-400 to-green-600"
        ></div>
      }
      @case ('help') {
        <div
          class="absolute top-0 left-0 w-full h-1 bg-linear-to-r from-purple-600 via-purple-400 to-purple-600"
        ></div>
      }
      @default {
        <div
          class="absolute top-0 left-0 w-full h-1 bg-linear-to-r from-amber-600 via-yellow-400 to-amber-600"
        ></div>
      }
    }
  `,
})
export class DecorativeLine {
  /** Color variant: 'error' (red), 'warn' (yellow), 'info' (blue), 'success' (green), 'help' (purple) */
  readonly color = input<PrimeNGDecorativeLineSeverity>();
}
