import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type { GetMovementsParams, VaultMovementDto } from '@core/api/models';
// Value import, not `import type`: Orval emits the enum as a runtime const beside the type, and the
// filter list is read off it.
import { VaultMovementType } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { InfiniteScroll, TableState } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe } from '@shared/money';
import {
  EmptyState,
  Explain,
  FilterPanel,
  GuideDrawer,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
} from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import { GoldCoinCatalog, ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { toDrawerRows } from './drawer-rows';

/**
 * Every movement type, in the order the contract declares them.
 *
 * <p>Read off the generated enum rather than retyped. A hand-written copy drops a new backend type
 * silently — no compile error, no test, and the history simply cannot be narrowed to the new rows.
 * Contrast <c>VALUABLE_KINDS</c>, which is explicit on purpose because it reorders the enum to put
 * scrap first; nothing reorders these.</p>
 */
const MOVEMENT_TYPES: readonly VaultMovementType[] = Object.values(VaultMovementType);

/**
 * ⭐ One drawer's history — and, for a single valuable, why it holds what it holds.
 *
 * <p><b>The question this screen exists for.</b> A shop owner read "Kasada ₺32.000 var" and asked
 * <i>"neden 32.000 var? Onun cevabı da belli değil."</i> Every movement behind it was already
 * recorded — ₺50.000 açılış, ₺42.000 satıştan, ₺60.000 hurdaya — and the list simply never added
 * them up, never said which fiş a row came from, and could not be narrowed to the cash at all.</p>
 *
 * <p><b>The running balance needs one valuable and the server decides that.</b> Down a mixed list the
 * column would print ₺32.000, then 5 adet, then 9,99 gr: three units that look like a series and are
 * not. It is also withheld under a movement-type filter, because a type filter punches holes in the
 * order and the rows it hides moved the drawer all the same. See <c>VaultMovementDto.BalanceAfter</c>.
 * Both conditions are <i>said</i> — {@link balanceNote} — because a column that silently vanishes
 * reads as a bug, and a reader who never picks a valuable never learns the column exists.</p>
 *
 * <p><b>The rows are projected, not computed in the template.</b> `toDrawerRows` decides the sign,
 * the tone, the route and whether the has figures are worth printing; the template binds fields.
 * The same shape `movement-rows.ts` uses for a fiş, and testable without rendering anything.</p>
 *
 * <p>375 px: filters collapse into `app-filter-panel` — four controls in a bare row is the filter row
 * nobody reaches — then the balance strip, then one card per movement with the running balance
 * stacked under the quantity.</p>
 */
@Component({
  selector: 'app-vault-movements',
  imports: [
    ButtonDirective,
    DatePicker,
    DatePipe,
    EmptyState,
    Explain,
    FilterPanel,
    FineGramPipe,
    FloatLabel,
    GuideDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    PageHeader,
    RouterLink,
    Select,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './vault-movements.html',
})
export class VaultMovements {
  private readonly api = inject(VaultsService);
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  protected readonly movements = inject(TableState<VaultMovementDto>);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  // ── The drawer ───────────────────────────────────────────────────────

  // Not suppressed, unlike the movement list below: this has no inline error state, so the toast is
  // its only report.
  private readonly vaultResource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getVaultSummary(params.id),
  });

  protected readonly vault = valueOr(this.vaultResource, null);

  // ── Which valuables this drawer has ever held ────────────────────────

  private readonly assetsResource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getVaultAssets(params.id),
  });

  /** Hoisted to a field: `valueOr` builds a computed, and calling it inside another rebuilds one. */
  protected readonly assets = valueOr(this.assetsResource, []);

  private readonly assetByKey = computed(
    () => new Map(this.assets().map((a) => [a.asset.assetKey, a])),
  );

  /**
   * The picked valuable.
   *
   * <p>Null while the option list is still in flight even though a key is set — which is exactly what
   * `params` below tests before it lets a request go out.</p>
   */
  private readonly selectedAsset = computed(() => {
    const key = this.criteria().assetKey;

    return key ? (this.assetByKey().get(key) ?? null) : null;
  });

  /**
   * What the drawer holds of it right now, named and counted — or null while nothing is picked.
   *
   * <p>Named here rather than in the template for the same reason the rows are: naming a valuable
   * and counting it in its own unit are `ValuableNamer`'s decisions, and a template that calls it
   * re-asks on every change-detection pass.</p>
   */
  protected readonly balanceStrip = computed(() => {
    const picked = this.selectedAsset();

    return picked === null
      ? null
      : {
          label: this.namer.label(picked.asset),
          quantity: this.namer.quantity(picked.asset, picked.quantity),
        };
  });

  protected readonly assetOptions = computed(() =>
    this.assets().map((asset) => ({
      value: asset.asset.assetKey,
      // The balance rides in the label: a valuable that has emptied reads "Çeyrek Altın · 0 adet",
      // which is the row somebody hunting "nereye gitti" is looking for.
      label: `${this.namer.label(asset.asset)} · ${this.namer.quantity(asset.asset, asset.quantity)}`,
    })),
  );

  protected readonly typeOptions = computed(() =>
    MOVEMENT_TYPES.map((value) => ({ value, label: this.t(`vault.movementType.${value}`) })),
  );

  // ── Filters ──────────────────────────────────────────────────────────

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one visit's dates alias the next one's.
  private static defaults() {
    return {
      assetKey: null as string | null,
      movementType: null as VaultMovementType | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(VaultMovements.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  /**
   * Why the running balance is not on screen, or null while it is.
   *
   * <p>Both cases are said out loud. The type filter's was already: a column that simply vanished
   * reads as a bug. The other is the screen's own silence — the balance is the answer this page
   * exists to give, and a reader who never happens to pick a valuable never finds out it is on
   * offer. That was the state the drawer was opened in every single time.</p>
   *
   * <p>Ordered: a type filter withholds the balance even when a valuable is picked, so it answers
   * first. Nothing is said while the option list is still arriving — there is not yet anything to
   * ask the reader to pick.</p>
   */
  protected readonly balanceNote = computed(() => {
    if (this.criteria().movementType !== null) return this.t('vaultMovements.typeFilterHidesBalance');
    if (this.criteria().assetKey !== null || !this.assets().length) return null;

    return this.t('vaultMovements.pickAssetForBalance');
  });

  protected readonly isLoading = computed(
    () => this.vaultResource.isLoading() || this.catalog.isLoading(),
  );

  /**
   * The list as the template renders it — every decision already made. See `drawer-rows.ts`.
   *
   * <p>A `computed` over the accumulated page rather than methods the template calls per row: those
   * re-ran on every change-detection pass, once per row per figure, and could not be tested without
   * rendering the screen.</p>
   */
  protected readonly rows = computed(() =>
    toDrawerRows(this.movements.accumulatedItems(), { namer: this.namer, t: this.t }),
  );

  constructor() {
    // Always accumulating: a drawer's history reads as one list on every screen size, and a
    // paginator would page the history rather than the page, which nobody expects here.
    this.movements.withInfiniteScroll().connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(VaultMovements.defaults()),
      params: (filters, page): GetMovementsParams | undefined => {
        const picked = filters.assetKey ? this.assetByKey().get(filters.assetKey) : undefined;

        // A valuable is chosen and the option list has not arrived. `undefined` — and only undefined
        // — means "fetch nothing"; returning the params without the asset keys would list the whole
        // drawer under a filter the user can see is set.
        if (filters.assetKey && !picked) return undefined;

        return {
          ...page,
          MovementType: filters.movementType ?? undefined,
          From: formatDay(filters.from),
          To: formatDay(filters.to),
          AssetKind: picked?.asset.kind,
          AssetCurrency: picked?.asset.currency ?? undefined,
          // `Karat` binds on the query string through `Enum.TryParse`, which never sees the JSON
          // name "14K" — it wants the numeric value. Same helper the product list uses.
          AssetPurity: toKaratQueryValue(picked?.asset.purity ?? null),
          AssetGoldCoinId: picked?.asset.goldCoinId ?? undefined,
        };
      },
      // Suppressed because the template renders the failure inline — otherwise one failed page
      // reaches the user twice.
      fetch: (params) => this.api.getMovements(this.id(), params, suppressErrors()),
    });
  }
}
