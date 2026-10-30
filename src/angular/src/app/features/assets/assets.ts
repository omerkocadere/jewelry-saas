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
import { RateLines } from '@shared/valuables/rate-lines/rate-lines';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { AssetSummary } from './asset-summary/asset-summary';
import { BankAssets } from './bank-assets/bank-assets';
import { ShelfAssets } from './shelf-assets/shelf-assets';
import { VaultAssets, vaultIsEmpty } from './vault-assets/vault-assets';

/**
 * ⭐ "Mağazada toplam kaç gram altınım var" — the question no screen could answer.
 *
 * <p><b>Two halves that had never met.</b> The Kasa screen counted the drawers; the dashboard counted the
 * shelves; nothing added them. In a real tenant the shelf is the larger half by a wide margin — thirty
 * grams in the çekmece against two kilos on the racks — so a jeweler reading either one was reading a
 * fraction and had no way to know it.</p>
 *
 * <p><b>One has, on this screen and on every other.</b> A shelf piece counts for net gram × (ayar +
 * işçilik) and a drawer's valuables count at the tenant's own has çarpanı and has milyemi — both of which
 * are what a fiş counts them at, which is what lets the two halves be added under one heading. What is
 * never printed is both figures for the same pieces: the difference is the tenant's own labour, and side
 * by side it reads as a permanent fake loss on every piece ever made.</p>
 *
 * <p><b>An owner's screen, enforced at the endpoint as well.</b> "How much does the tenant hold, across its
 * branches" is not a counter question. The server's cost redaction is not made redundant by that
 * policy: a policy is one edit away from being loosened, and the figure would still be a cost the
 * morning after. See <c>AssetsDto</c> for the full list of sums this screen refuses to make.</p>
 *
 * <p><b>Totals first, then the places.</b> A row of summary tiles of one shape — gold, silver, money,
 * each split by where it sits — and under it one card per place: Kasada and Bankada in one column,
 * Rafta in the other, which is about as long as the two together. Every part of every tile's bar has
 * the card that lists it, and every card heads itself the same way: its name, and what it holds. One
 * column on a phone, in the same order.</p>
 */
@Component({
  selector: 'app-assets',
  imports: [
    AssetSummary,
    BankAssets,
    EmptyState,
    GuideDrawer,
    LoadError,
    PageHeader,
    RateLines,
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

  /** What the money on the screen was divided by — said once in the page header, not in a tile. */
  protected readonly rates = computed(() => this.assets()?.moneyInGold.rates ?? []);

  protected readonly isLoading = computed(
    () => this.resource.isLoading() || this.catalog.isLoading(),
  );
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /**
   * Nothing in the drawers, nothing at the bank and nothing on the shelves.
   *
   * <p>Gated on the value rather than on a count, so the screen never paints itself in full and then
   * swaps to a refusal — empty, failed and still loading are three states, never two. Fixed-cost stock
   * counts: a tenant selling only watches is not a tenant holding nothing. So does money at the bank: a new
   * tenant's first step is typing its account's opening balance, and the screen then hid the very card
   * and tile that balance belongs on.</p>
   */
  protected readonly isEmpty = computed(() => {
    const assets = this.assets();
    if (assets === null) return false;

    const shelf = assets.shelf;

    return (
      vaultIsEmpty(assets.vault) &&
      assets.bank.every((account) => account.amount === 0) &&
      shelf.rows.length === 0 &&
      shelf.fixed.productCount === 0
    );
  });

  protected reload(): void {
    this.resource.reload();
  }
}
