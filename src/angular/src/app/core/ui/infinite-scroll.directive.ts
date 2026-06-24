import {
  afterNextRender,
  DestroyRef,
  Directive,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';

/**
 * Sentinel directive for scroll-driven (infinite) loading. Place on an empty element at the
 * bottom of a list; emits `scrolled` when that element enters the viewport (with a prefetch
 * margin). IntersectionObserver is a browser DOM API, so it is set up in `afterNextRender`
 * (correct one-time hook in a zoneless app) and torn down via DestroyRef.
 *
 * The observer only reports intersection *changes*, so a naive "emit on intersect" stalls when a
 * freshly appended page is too short to push the sentinel back out of the prefetch margin (short
 * result page, or a very tall/wide viewport) — there is no scroll left to re-arm it. To avoid that,
 * the latest intersection state is mirrored into a signal and the emit decision lives in an
 * `effect`: it re-evaluates both when the sentinel scrolls into view *and* when `disabled` flips
 * back to false after a load completes. So if the sentinel is still visible once loading ends, the
 * next page is requested immediately. Emissions are paced by the consumer toggling `disabled`
 * (`loading || !hasNextPage`) — without that guard the effect would emit in a tight loop.
 */
@Directive({ selector: '[appInfiniteScroll]' })
export class InfiniteScroll {
  /** Prefetch margin: emit slightly before the sentinel is fully in view for a smoother feel. */
  readonly rootMargin = input('200px');

  /** Suppresses emissions while true. Pass `loading || !hasNextPage`. */
  readonly disabled = input(false);

  readonly scrolled = output<void>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);

  /** Latest intersection state from the observer, lifted into reactive state. */
  private readonly intersecting = signal(false);

  constructor() {
    afterNextRender(() => {
      const observer = new IntersectionObserver(
        (entries) => this.intersecting.set(entries[0].isIntersecting),
        { rootMargin: this.rootMargin() },
      );
      observer.observe(this.host.nativeElement);
      this.destroyRef.onDestroy(() => observer.disconnect());
    });

    effect(() => {
      if (this.intersecting() && !this.disabled()) this.scrolled.emit();
    });
  }
}
