import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type { GetMovementsParams, VaultMovementDto, VaultMovementLinkDto } from '@core/api/models';
// Value import, not `import type`: Orval emits the enum as a runtime const beside the type, and the
// filter list is read off it.
import { VaultMovementType } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { InfiniteScroll, TableState } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe, signToneClass } from '@shared/money';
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
import { GoldCoinCatalog, kindIcon, ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';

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
 * order and the rows it hides moved the drawer all the same. See <c>VaultMovementDto.BalanceAfter</c>.</p>
 *
 * <p><b>Nothing linked to this screen until now.</b> `/my-vault/:id` had no `routerLink` anywhere in
 * the app — the drawer card's only button opened the "record a movement" dialog. The answer a jeweler
 * was looking for could not be reached without typing the URL.</p>
 *
 * <p>375 px: filters collapse into `app-filter-panel` — four controls in a bare row is the filter row
 * nobody reaches — then the balance strip, then one card per movement with the running balance
 * stacked under the quantity.</p>
 */
@Component({
  selector: 'app-vault-movements',
  imports: [FineGramPipe, 
    ButtonDirective,
    DatePicker,
    DatePipe,
    EmptyState,
    Explain,
    FilterPanel,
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
  protected readonly namer = inject(ValuableNamer);
  protected readonly movements = inject(TableState<VaultMovementDto>);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  protected readonly icon = kindIcon;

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

  private readonly assetByKey = computed(() => new Map(this.assets().map((a) => [a.asset.assetKey, a])));

  /**
   * The picked valuable, for the balance strip.
   *
   * <p>Null while the option list is still in flight even though a key is set — which is exactly what
   * `params` below tests before it lets a request go out.</p>
   */
  protected readonly selectedAsset = computed(() => {
    const key = this.criteria().assetKey;

    return key ? (this.assetByKey().get(key) ?? null) : null;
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

  /** Said on screen rather than left as a column that silently vanished. */
  protected readonly balanceHiddenByType = computed(() => this.criteria().movementType !== null);

  protected readonly isLoading = computed(
    () => this.vaultResource.isLoading() || this.catalog.isLoading(),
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

  // ── Presenting a row ─────────────────────────────────────────────────

  protected quantityClass(quantity: number): string {
    return quantity > 0 ? 'text-accent-success' : 'text-accent-error';
  }

  /**
   * The quantity with an explicit sign: `+5 adet`, `−12.400,00 ₺`.
   *
   * A sign rather than a word beside it. Direction is already what most movement types mean — a
   * "Çıkış" row labelled "Çıkış" twice is a stutter — but it cannot be left to colour alone, which
   * never carries meaning by itself. A leading sign is text, reads at a glance, and stays correct
   * for the one type whose name does not imply a direction: a count adjustment.
   */
  protected signedQuantity(movement: VaultMovementDto): string {
    const magnitude = this.namer.quantity(movement.asset, Math.abs(movement.quantity));

    // U+2212 MINUS SIGN, not a hyphen: it aligns with the digits in a tabular-nums column.
    return `${movement.quantity > 0 ? '+' : '−'}${magnitude}`;
  }

  /** What the drawer held after this row, in the valuable's own unit. */
  /** Positive is better — the ordinary rule for a gain. */
  protected readonly signTone = signToneClass;

  /**
   * What the drawer gave up, what the movement came to, and the gap — already formatted.
   *
   * <p>The three figures the trade reads a fiş by, on every drawer row: a hurda taken in under the
   * shop’s own milyem earns the gap, a payout of lira the rate moved under earns what the rate
   * did. One rule, read in the direction of travel, so a purchase and a payout wear the same three
   * words.</p>
   *
   * <p><b>Null for a reader who may not see cost</b> — the server withholds the pair rather than
   * the screen, so a seller reading the endpoint directly gets the same answer — and null while
   * the movement could not be valued, which the row then simply does not mention. A dash beside
   * three headings would be three questions the row cannot answer.</p>
   */
  protected figures(movement: VaultMovementDto): {
    cost: number;
    value: number;
    profit: number;
  } | null {
    const { costBasisPureGold: cost, pureGoldValue: value, realizedProfitPureGold: profit } = movement;

    return cost === null || cost === undefined
      || value === null || value === undefined
      || profit === null || profit === undefined
      ? null
      : { cost, value, profit };
  }

  protected balanceAfter(movement: VaultMovementDto): string | null {
    return movement.balanceAfter === null || movement.balanceAfter === undefined
      ? null
      : this.namer.quantity(movement.asset, movement.balanceAfter);
  }

  /**
   * Where the row leads, as this app spells its routes.
   *
   * <p>The server sends a target and an id, never a URL — and the id is the thing to <b>open</b>,
   * which on a collection is the customer rather than the ledger entry the movement came from.</p>
   */
  protected linkTo(link: VaultMovementLinkDto): unknown[] {
    switch (link.target) {
      case 'SaleDocument':
        return ['/sales', link.id];
      case 'VaultTransfer':
        return ['/my-vault/transfers', link.id];
      default:
        return ['/customers', link.id, 'statement'];
    }
  }
}
