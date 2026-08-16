import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { AiStudioInspirationsService } from '@core/api/ai-studio-inspirations/ai-studio-inspirations.service';
import type { AiStudioInspirationDto, GetInspirationsParams } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { InfiniteScroll, TableState } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { ImagePreview, InfiniteScrollFooter, PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';
import { AiStudioDirectionCatalog } from '../ai-studio-direction-catalog';
import { injectOptimisticFavorites } from '../optimistic-favorites';

const PAGE_SIZE = 24;

/**
 * Which slice of the gallery is on screen. A VIEW, not a filter — which is why it lives in its own signal
 * rather than in the filter criteria: "clear filters" should not throw the jeweler back to another view, and
 * choosing a view should not light up the active-filter badge.
 *
 * `recent` exists because a most-used ordering ossifies — see `AiStudioInspiration.RecentWindow`.
 */
type GalleryMode = 'all' | 'recent' | 'favorites';

/**
 * The curated inspiration gallery, as a jeweler sees it: exemplar renders the platform has picked
 * out, most-used first, filterable by scene and by what this tenant has starred. One click sends the
 * look to the create page, where it is applied to the jeweler's OWN product photo — the same
 * recipe-reuse path the library's "generate in this style" already uses, at the usual credit cost.
 *
 * <b>Nothing here names where a look came from</b>, and the API makes that structural rather than a
 * rule to remember: {@link AiStudioInspirationDto} has no source-tenant, source-asset or source-photo
 * field at all. The image on screen is another jeweler's real piece, so its owner stays anonymous.
 *
 * Kept as its own component rather than sharing a tile with the library: the DTOs differ, the badges
 * differ, the favourite is a different entity behind a different endpoint (a per-tenant join row, not
 * a flag on the asset), and the two action rows have no button in common. A shared tile would be a
 * generic shell with a badge slot and an action slot — an abstraction over two things that only
 * happen to be square.
 */
@Component({
  selector: 'app-ai-studio-inspirations',
  imports: [
    RouterLink,
    SIGNAL_FORM,
    ButtonModule,
    PageHeader,
    Card,
    ImagePreview,
    InfiniteScroll,
    InfiniteScrollFooter,
    Message,
    Skeleton,
    SelectModule,
    SelectButton,
    FormsModule,
    Tooltip,
  ],
  providers: [TableState],
  templateUrl: './ai-studio-inspirations.html',
})
export class AiStudioInspirations {
  private readonly client = inject(AiStudioInspirationsService);
  private readonly router = inject(Router);
  protected readonly t = injectT();

  protected readonly gallery = inject(TableState<AiStudioInspirationDto>);

  /** The same shared, once-per-session direction catalog the library and create page read, so the
   *  scene vocabulary is identical everywhere and the list is fetched once. */
  private readonly directionCatalog = inject(AiStudioDirectionCatalog);
  protected readonly directions = this.directionCatalog.directions;
  protected readonly directionsError = this.directionCatalog.error;

  // A factory, not a constant — `clear` hands the result straight to the model.
  private static filterDefaults() {
    return {
      creativeDirectionKey: null as string | null,
    };
  }

  private readonly criteria = signal(AiStudioInspirations.filterDefaults());
  protected readonly filterForm = form(this.criteria);

  protected readonly mode = signal<GalleryMode>('all');

  protected readonly modeOptions = computed(() => [
    { label: this.t('aiStudio.inspirations.viewAll'), value: 'all' as GalleryMode },
    { label: this.t('aiStudio.inspirations.viewRecent'), value: 'recent' as GalleryMode },
    { label: this.t('aiStudio.inspirations.viewFavorites'), value: 'favorites' as GalleryMode },
  ]);

  /** Optimistic star state + the debounced per-row write — the same helper the library grid uses. */
  private readonly favorites = injectOptimisticFavorites(
    (id, next) => this.client.setInspirationFavorite(id, { isFavorite: next }),
    // Unstarring inside the favourites view removes the row from the result set — reload so the tile
    // drops out, instead of lingering with an empty star in a list that means "starred".
    (_id, next) => {
      if (this.mode() === 'favorites' && !next) this.gallery.reload();
    },
  );

  /** "Nothing here" means something different per view — see the empty state in the template. */
  protected readonly emptyMessage = computed(() => {
    const key = { all: 'empty', recent: 'noRecent', favorites: 'noFavorites' }[this.mode()];
    return this.t(`aiStudio.inspirations.${key}`);
  });

  protected readonly initialLoading = computed(
    () => this.gallery.status() === 'loading' && this.gallery.accumulatedItems().length === 0,
  );

  protected readonly skeletons = Array.from({ length: 8 });

  constructor() {
    this.gallery.withPageSize(PAGE_SIZE).connectSource({
      criteria: this.criteria,
      debounceMs: 200,
      clear: () => this.criteria.set(AiStudioInspirations.filterDefaults()),
      // `params` runs in a reactive computed, so reading the view signal here is all it takes to refetch
      // when the view changes — no manual reload(). An inactive flag is `undefined`, not `false`: the
      // generated params type is `boolean | undefined`, and undefined is what drops the key from the query
      // string entirely rather than sending `FavoritesOnly=false`.
      params: (f, page): GetInspirationsParams => {
        const mode = this.mode();
        return {
          ...page,
          CreativeDirectionKey: f.creativeDirectionKey,
          FavoritesOnly: mode === 'favorites' ? true : undefined,
          RecentOnly: mode === 'recent' ? true : undefined,
        };
      },
      // Toast suppressed — the grid renders the failure inline, so the global handler would hit the
      // user a second time for one failed page.
      fetch: (params) =>
        this.client.getInspirations(params, {
          context: new HttpContext().set(SUPPRESS_ERRORS, 'all'),
        }),
    });
  }

  protected isFavorite(item: AiStudioInspirationDto): boolean {
    return this.favorites.isFavorite(item.id, item.isFavorite);
  }

  protected toggleFavorite(item: AiStudioInspirationDto): void {
    this.favorites.toggle(item.id, item.isFavorite);
  }

  /**
   * Switch view. `reload()` and not a bare `mode.set()`: {@link TableState.first} resets only when the
   * CRITERIA change, and the view is deliberately not one of them (see {@link GalleryMode}). Without it
   * a user who has scrolled three pages fetches the new view at `PageNumber=3`, and `accumulatedItems`
   * appends to — rather than replaces — the tiles from the view they just left.
   */
  protected setMode(next: GalleryMode): void {
    if (next === this.mode()) return;
    this.mode.set(next);
    this.gallery.reload();
  }

  /** The way out of an empty `recent` or `favorites` view. */
  protected showAll(): void {
    this.setMode('all');
  }

  /**
   * "Generate one like this": open the create page in reproduce mode against this inspiration. The id
   * rides in the URL so a refresh survives; the thumbnail rides in navigation state as a best-effort
   * banner image. The jeweler still uploads (or picks) their own product photo there — an inspiration
   * supplies the look, never the subject.
   */
  protected generateLike(item: AiStudioInspirationDto): void {
    this.router.navigate(['/ai-studio'], {
      queryParams: { inspirationFrom: item.id },
      state: { recipeThumb: item.url },
    });
  }
}
