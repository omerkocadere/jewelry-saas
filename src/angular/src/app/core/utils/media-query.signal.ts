import { DestroyRef, DOCUMENT, inject, Signal, signal } from '@angular/core';

/**
 * Tracks a CSS media query as a signal, kept live for as long as the injector that created it.
 *
 * Two services had grown their own copy of this — the layout breakpoint in `NavigationStore` and the
 * OS colour-scheme query in `ThemeManager` — down to a verbatim-identical comment, and they had
 * already diverged on the part that matters: one removed its listener on destroy and the other never
 * did. There is exactly one right answer here, so it lives in one place.
 *
 * Must be called from an injection context (a field initializer or constructor).
 *
 * @param query A media query string, e.g. `'(max-width: 767px)'`.
 */
export function mediaQuerySignal(query: string): Signal<boolean> {
  // Reached through the document rather than a global: `window` is absent outside a browser (SSR,
  // some test environments), and `matchMedia` is absent on some older embedded webviews.
  const mediaQuery = inject(DOCUMENT).defaultView?.matchMedia?.(query) ?? null;

  // Held rather than re-queried: `matchMedia()` returns a *new* MediaQueryList per call, so reading
  // `.matches` and attaching the listener through separate calls would watch two different objects.
  const matches = signal(mediaQuery?.matches ?? false);

  if (mediaQuery) {
    // An AbortController lets the platform drop the listener on destroy, so nothing has to park a
    // stable function reference just to hand it back to removeEventListener.
    const listener = new AbortController();
    inject(DestroyRef).onDestroy(() => listener.abort());

    mediaQuery.addEventListener('change', (event) => matches.set(event.matches), {
      signal: listener.signal,
    });
  }

  return matches.asReadonly();
}
