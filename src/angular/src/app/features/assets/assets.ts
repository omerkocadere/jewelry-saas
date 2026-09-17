import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { AssetsService } from '@core/api/assets/assets.service';
import type { GetAssetsParams } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { EmptyState, Explain, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { ShelfAssets } from './shelf-assets/shelf-assets';
import { VaultAssets, vaultIsEmpty } from './vault-assets/vault-assets';

/**
 * ⭐ "Mağazada toplam kaç gram altınım var" — the question no screen could answer.
 *
 * <p><b>Two halves that had never met.</b> The Kasa screen counted the drawers; the dashboard counted the
 * shelves; nothing added them. In a real shop the shelf is the larger half by a wide
 * margin — thirty grams in the çekmece against two kilos on the racks — so a jeweler reading either
 * one was reading a fraction and had no way to know it.</p>
 *
 * <p><b>No cost against metal, and that is the design rather than an omission.</b> A piece's cost in
 * has carries its işçilik and the metal inside it does not: the ring in the fixture cost 5,131 has and
 * holds 4,626. Printing both invites the subtraction, and the subtraction is a permanent fake loss
 * equal to the shop's own labour on every piece it has ever made. The card's has is what a fiş counts
 * when the piece is sold, and the profit is worked out there; this screen answers only what metal the
 * shop physically holds. Stock priced by the piece carries its own cost here and may: it holds no
 * metal, so nothing on this screen could be subtracted from it.</p>
 *
 * <p><b>An owner's screen, enforced at the endpoint.</b> "How much does the shop hold, across its
 * branches" is not a counter question — a seller reads the drawers they work under Kasalarım and their
 * shelves under Ürünler. It was open once, on the argument that it carried no money; the has total
 * times the gram rate the counter already reads is one multiplication, so that argument was thin even
 * before fixed-cost stock brought its cost onto the screen.</p>
 *
 * <p><b>The drawer half is metal-only, never the Kasa screen's has total.</b> That total converts cash
 * at today's gold rate, so adding shelf metal to it would print a figure that is part gold and part
 * money under a heading reading "elimdeki altın". See <c>AssetsDto</c> for the full list of sums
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
    Card,
  ],
  templateUrl: './assets.html',
})
export class Assets {
  private readonly api = inject(AssetsService);
  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  // Injected but not read here: the rows name their coins through `ValuableNamer`, and the catalog
  // has to be in flight before the first row paints or every coin reads "unknown" and then flips.
  private readonly catalog = inject(GoldCoinCatalog);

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
      this.api.getAssets(
        { StoreId: params.storeId ?? undefined } satisfies GetAssetsParams,
        suppressErrors(),
      ),
  });

  // `valueOr`, never `value() ?? null`: `value()` THROWS while the resource is in an error state, so
  // the fallback never runs and the throw aborts change detection. Hoisted because it builds a
  // computed.
  protected readonly assets = valueOr(this.resource, null);

  protected readonly isLoading = computed(
    () => this.resource.isLoading() || this.catalog.isLoading(),
  );
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /**
   * Nothing in the drawers and nothing on the shelves.
   *
   * <p>Gated on the value rather than on a count, so the screen never paints itself in full and then
   * swaps to a refusal — empty, failed and still loading are three states, never two.</p>
   */
  protected readonly isEmpty = computed(() => {
    const assets = this.assets();
    if (assets === null) return false;

    // Fixed-cost stock counts. A shop selling only watches has an empty drawer and no hallmark row,
    // and collapsing to "elinde bir şey görünmüyor" over a shelf full of them is the same erasure the
    // shelf card was rewritten to undo — just one floor up.
    const shelf = assets.shelf;

    return vaultIsEmpty(assets.vault) && shelf.rows.length === 0 && shelf.fixed.productCount === 0;
  });

  protected reload(): void {
    this.resource.reload();
  }
}
