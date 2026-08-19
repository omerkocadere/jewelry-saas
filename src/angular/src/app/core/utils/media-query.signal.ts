import { DestroyRef, DOCUMENT, inject, Signal, signal } from '@angular/core';

/**
 * Tailwind's stops, spelled once.
 *
 * Five literals had accumulated across five files, in three syntaxes, and two of them were exact
 * complements of the same stop written in opposite directions — nothing told a reader that
 * `(width >= 40rem)` and `(max-width: 639px)` are the two sides of `sm`. Naming them puts the pair
 * in view; the *reason* a call site wants that edge stays at the call site, where it belongs.
 *
 * The strings are preserved verbatim rather than normalised to one syntax. `767px` and `639px` are
 * the deliberate one-under form their callers documented, and rewriting them as `< 48rem` / `< 40rem`
 * would move each boundary by a pixel.
 */
export const BREAKPOINT = {
  belowSm: '(max-width: 639px)',
  atLeastSm: '(width >= 40rem)',
  belowMd: '(max-width: 767px)',
  belowLg: '(width < 64rem)',
  atLeastLg: '(width >= 64rem)',
} as const;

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
