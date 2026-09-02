import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { AssetsService } from '@core/api/assets/assets.service';
import type { GetAssetsParams } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { EmptyState, Explain, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { ShelfAssets } from './shelf-assets/shelf-assets';
import { VaultAssets } from './vault-assets/vault-assets';

/**
 * ⭐ "Dükkânda toplam kaç gram altınım var" — the question no screen could answer.
 *
 * <p><b>Two halves that had never met.</b> The position screen counted the drawers; the dashboard
 * counted the shelves; nothing added them. In a real shop the shelf is the larger half by a wide
 * margin — thirty grams in the çekmece against two kilos on the racks — so a jeweler reading either
 * one was reading a fraction and had no way to know it.</p>
 *
 * <p><b>No cost here, and that is the design rather than an omission.</b> A piece's cost in has
 * carries its işçilik and the metal inside it does not: the ring in the fixture cost 5,131 has and
 * holds 4,626. Printing both invites the subtraction, and the subtraction is a permanent fake loss
 * equal to the shop's own labour on every piece it has ever made. Cost lives on Kasa Pozisyonu, where
 * both sides of every subtraction are metal — and splitting them is also what lets this screen be
 * readable by a seller while that one stays admin-only.</p>
 *
 * <p><b>The drawer half is metal-only, never the position's "bugünkü değer".</b> That total converts
 * cash at today's gold price, so adding shelf metal to it would print a figure that is part gold and
 * part money under a heading reading "elimdeki altın". See <c>AssetsDto</c> for the full list of sums
 * this screen refuses to make.</p>
 *
 * <p>375 px: the three-line answer first, then the two sections that explain it. One column, widening
 * to two from `lg`.</p>
 */
@Component({
  selector: 'app-assets',
  imports: [
    EmptyState,
    Explain,
    FineGramPipe,
    GuideDrawer,
    LoadError,
    PageHeader,
    RouterLink,
    Select,
    SettlementPipe,
    ShelfAssets,
    SIGNAL_FORM,
    Skeleton,
    VaultAssets,
  ],
  templateUrl: './assets.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Assets {
  private readonly api = inject(AssetsService);
  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  // Injected but not read here: the rows name their coins through `ValuableNamer`, and the catalog
  // has to be in flight before the first row paints or every coin reads "unknown" and then flips.
  private readonly catalog = inject(GoldCoinCatalog);

  /** Only an admin can open the cost screen, so only an admin is offered the way there. */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  // A factory, not a constant: `clear` would hand its result straight to the model, and a shared
  // object would let one visit's selection alias the next one's.
  private static defaults() {
    return { storeId: null as number | null };
  }

  private readonly criteria = signal(Assets.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly storeOptions = computed(() =>
    this.lookup.stores().map((store) => ({ value: store.id, label: store.name })),
  );

  // Toast suppressed: the template shows a failure inline, and without this the same failure hits
  // the user twice.
  private readonly resource = rxResource({
    params: () => ({ storeId: this.criteria().storeId }),
    stream: ({ params }) =>
      this.api.getAssets({ StoreId: params.storeId ?? undefined } satisfies GetAssetsParams, suppressErrors()),
  });

  // `valueOr`, never `value() ?? null`: `value()` THROWS while the resource is in an error state, so
  // the fallback never runs and the throw aborts change detection. Hoisted because it builds a
  // computed.
  protected readonly assets = valueOr(this.resource, null);

  protected readonly isLoading = computed(() => this.resource.isLoading() || this.catalog.isLoading());
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /**
   * Nothing in the drawers and nothing on the shelves.
   *
   * <p>Gated on the value rather than on a count, so the screen never paints itself in full and then
   * swaps to a refusal — empty, failed and still loading are three states, never two.</p>
   */
  protected readonly isEmpty = computed(() => {
    const assets = this.assets();

    return (
      assets !== null &&
      assets.vault.rows.length === 0 &&
      assets.vault.inTransit.length === 0 &&
      assets.vault.cash.length === 0 &&
      assets.shelf.rows.length === 0
    );
  });

  protected reload(): void {
    this.resource.reload();
  }
}
