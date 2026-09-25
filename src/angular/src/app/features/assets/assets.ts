import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { AssetsService } from '@core/api/assets/assets.service';
import type { GetAssetsParams } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { MetalSummary } from './metal-summary/metal-summary';
import { MoneySummary } from './money-summary/money-summary';
import { ShelfAssets } from './shelf-assets/shelf-assets';
import { VaultAssets, vaultIsEmpty } from './vault-assets/vault-assets';

/**
 * ⭐ "Mağazada toplam kaç gram altınım var" — the question no screen could answer.
 *
 * <p><b>Two halves that had never met.</b> The Kasa screen counted the drawers; the dashboard counted the
 * shelves; nothing added them. In a real shop the shelf is the larger half by a wide margin — thirty
 * grams in the çekmece against two kilos on the racks — so a jeweler reading either one was reading a
 * fraction and had no way to know it.</p>
 *
 * <p><b>One has, on this screen and on every other.</b> A shelf piece counts for net gram × (ayar +
 * işçilik) and a drawer's valuables count at the shop's own has çarpanı and has milyemi — both of which
 * are what a fiş counts them at, which is what lets the two halves be added under one heading. What is
 * never printed is both figures for the same pieces: the difference is the shop's own labour, and side
 * by side it reads as a permanent fake loss on every piece ever made.</p>
 *
 * <p><b>An owner's screen, enforced at the endpoint as well.</b> "How much does the shop hold, across its
 * branches" is not a counter question. The server's cost redaction is not made redundant by that
 * policy: a policy is one edit away from being loosened, and the figure would still be a cost the
 * morning after. See <c>AssetsDto</c> for the full list of sums this screen refuses to make.</p>
 *
 * <p><b>Four cards, one grid.</b> Gold beside money, the drawers beside the shelves — two equal columns
 * from `lg`, so every card edge lines up with the one under it, and one column on a phone in the same
 * order: the answer first, then the places that explain it.</p>
 */
@Component({
  selector: 'app-assets',
  imports: [
    EmptyState,
    GuideDrawer,
    LoadError,
    MetalSummary,
    MoneySummary,
    PageHeader,
    Select,
    ShelfAssets,
    SIGNAL_FORM,
    Skeleton,
    VaultAssets,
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

  // `valueOr`, never `value() ?? null`: `value()` THROWS while the resource is in an error state.
  protected readonly assets = valueOr(this.resource, null);

  protected readonly isLoading = computed(
    () => this.resource.isLoading() || this.catalog.isLoading(),
  );
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /** Whether there is any money to state — cash in a drawer, or an account at the bank. */
  protected readonly hasMoney = computed(() => {
    const assets = this.assets();

    return assets !== null && (assets.vault.cash.length > 0 || assets.bank.length > 0);
  });

  /**
   * Nothing in the drawers and nothing on the shelves.
   *
   * <p>Gated on the value rather than on a count, so the screen never paints itself in full and then
   * swaps to a refusal — empty, failed and still loading are three states, never two. Fixed-cost stock
   * counts: a shop selling only watches is not a shop holding nothing.</p>
   */
  protected readonly isEmpty = computed(() => {
    const assets = this.assets();
    if (assets === null) return false;

    const shelf = assets.shelf;

    return vaultIsEmpty(assets.vault) && shelf.rows.length === 0 && shelf.fixed.productCount === 0;
  });

  protected reload(): void {
    this.resource.reload();
  }
}
