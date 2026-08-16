import { Component, input, type Signal } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/**
 * The slice of `TableState` this footer reads.
 *
 * A structural interface and not `TableState<unknown>`, which does not compile: `TableState` holds a
 * private `#idSelector` field, and a JS private makes the class nominally typed — `TableState<Dto>`
 * is then assignable to no other instantiation, bivariant method parameters or not. Naming the four
 * members is also the honest contract: this component reads paging status, never rows.
 */
export interface InfiniteScrollFooterState {
  status: Signal<'idle' | 'loading' | 'success' | 'error'>;
  /** A `loadMore()` page failed, as opposed to the initial load. */
  loadMoreError: Signal<boolean>;
  hasMore: Signal<boolean>;
  /** Re-fetches the failed page, keeping everything already accumulated. */
  refresh(): void;
}

/**
 * The strip under an infinite-scroll grid: "loading more", a failed-page retry, or "that's everything".
 *
 * Extracted because three grids had grown the same eighteen lines — product-list, the AI Studio
 * library, and now the inspiration gallery — and it takes no parameters beyond the state it reads.
 * The `aria-live` region and the retry-vs-end-of-list branch are the parts worth having in one place:
 * `hasMore()` reads false on error too, so a grid that forgets the `loadMoreError()` branch tells the
 * user it has reached the end when a page actually failed.
 *
 * The sentinel itself (`appInfiniteScroll`) stays with the caller — it belongs inside whatever
 * `@if` gates the grid, and lifting it here would tie its lifecycle to this footer's.
 */
@Component({
  selector: 'app-infinite-scroll-footer',
  imports: [ButtonDirective],
  templateUrl: './infinite-scroll-footer.html',
})
export class InfiniteScrollFooter {
  protected readonly t = injectT();

  /** The grid's `TableState`, narrowed to what this reads — see {@link InfiniteScrollFooterState}. */
  readonly state = input.required<InfiniteScrollFooterState>();

  /**
   * What "you've reached the bottom" says on this grid — "Tüm ürünler yüklendi" on products, "Tüm
   * varyasyonlar yüklendi" in the library. Required, not defaulted: naming what ran out is worth more
   * than one shared string, and a generic fallback is exactly what a caller would silently settle for.
   * It is also the only line here that differs between grids — the loading and error messages were
   * already word-for-word identical in every namespace, so those stay shared and are not inputs.
   */
  readonly endOfResultsLabel = input.required<string>();
}
