import { ApplicationRef, DOCUMENT, inject } from '@angular/core';

/** Applies a state change inside a View Transition, cross-fading the layout it produces. */
export type RunViewTransition = (change: () => void) => void;

/**
 * Wraps a signal write in a View Transition, so layout changes CSS cannot animate — a flex-direction
 * flip, an element appearing, a row becoming a column — cross-fade instead of snapping.
 *
 * Two details make this correct in a zoneless app, and both are easy to get wrong:
 *
 * - **The callback awaits `ApplicationRef.whenStable()`.** A signal write only *schedules* change
 *   detection; the DOM is not updated synchronously. Without the await, the browser captures its
 *   "after" snapshot before the layout has changed and cross-fades two identical frames — no visible
 *   animation, then an abrupt snap once rendering catches up.
 * - **A cancelled transition is not an error.** Toggling again mid-animation makes the browser
 *   cancel the first one and reject its `finished` promise. That is expected, so it is swallowed
 *   rather than left to surface as an unhandled rejection.
 *
 * Falls back to applying the change directly where the API is missing.
 *
 * Lives here rather than in the store that first needed it: running an animation is a view concern,
 * and `NavigationStore` had grown a comment describing markup in the shell's template to justify
 * owning it. Must be called from an injection context.
 */
export function injectViewTransition(): RunViewTransition {
  const document = inject(DOCUMENT);
  const appRef = inject(ApplicationRef);

  return (change) => {
    if (typeof document.startViewTransition !== 'function') {
      change();
      return;
    }

    document
      .startViewTransition(async () => {
        change();
        await appRef.whenStable();
      })
      .finished.catch(() => undefined);
  };
}
