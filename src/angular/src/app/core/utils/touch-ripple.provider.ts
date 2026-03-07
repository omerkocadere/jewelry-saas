import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import {
  EnvironmentProviders,
  inject,
  PLATFORM_ID,
  provideEnvironmentInitializer,
} from '@angular/core';

/**
 * Fixes PrimeNG Ripple on touch devices.
 *
 * Root cause: PrimeNG Ripple (v21) only listens to `mousedown`. Mobile browsers
 * delay synthesizing `mousedown` for non-button elements to distinguish tap vs.
 * scroll intent — so ripple never fires on <a> or <div> elements on touch screens.
 *
 * Solution: A single document-level `touchstart` listener (passive, zero overhead)
 * that finds any `.p-ripple` ancestor and dispatches a synthetic `mousedown` with
 * the correct coordinates. PrimeNG's existing handler picks it up immediately.
 *
 * Why this is better than `touch-action: manipulation` (CSS):
 *   - manipulation disables double-tap zoom — this does not.
 *   - Pinch-to-zoom is fully preserved.
 *   - Scroll behavior is fully preserved.
 *
 * Why this is better than a per-element directive:
 *   - Zero template changes — all current & future pRipple elements just work.
 *   - Single listener instead of N listeners.
 *   - Registered once at app bootstrap, cleaned up on page unload automatically.
 *
 * Usage: add `provideTouchRipple()` to the providers array in app.config.ts.
 */
export function provideTouchRipple(): EnvironmentProviders {
  return provideEnvironmentInitializer(() => {
    const document = inject(DOCUMENT);
    const platformId = inject(PLATFORM_ID);

    if (!isPlatformBrowser(platformId)) return;

    document.addEventListener(
      'touchstart',
      (event: TouchEvent) => {
        const touch = event.touches[0];
        if (!touch) return;

        // Walk up the DOM to find the nearest .p-ripple ancestor.
        // Element.closest() is a single native browser call — negligible cost.
        const target = (event.target as HTMLElement).closest<HTMLElement>('.p-ripple');

        // Skip if no ripple target found, or if it's a native <button>:
        // buttons already receive synthetic mousedown immediately on touch,
        // so we'd cause a double-ripple if we dispatch again.
        if (!target || target instanceof HTMLButtonElement) return;

        // Dispatch a synthetic mousedown with touch coordinates.
        // PrimeNG reads event.pageX/pageY which browsers auto-compute as
        // clientX + scrollX, so no manual offset calculation needed.
        target.dispatchEvent(
          new MouseEvent('mousedown', {
            bubbles: false,
            cancelable: true,
            clientX: touch.clientX,
            clientY: touch.clientY,
            screenX: touch.screenX,
            screenY: touch.screenY,
          }),
        );
      },
      { passive: true },
    );
  });
}
