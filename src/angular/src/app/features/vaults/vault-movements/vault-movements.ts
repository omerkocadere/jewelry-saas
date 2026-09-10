import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type { GetMovementsParams, VaultMovementDto } from '@core/api/models';
// Value import, not `import type`: Orval emits the enum as a runtime const beside the type, and the
// filter list is read off it.
import { VaultMovementType } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { injectLocalStorage } from '@core/utils/local-storage';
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
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { groupByDay, toDrawerRows } from './drawer-rows';

/**
 * Every movement type, in the order the contract declares them.
 *
 * <p>Read off the generated enum rather than retyped. A hand-written copy drops a new backend type
 * silently — no compile error, no test, and the history simply cannot be narrowed to the new rows.
 * Contrast <c>VALUABLE_KINDS</c>, which is explicit on purpose because it reorders the enum to put
 * scrap first; nothing reorders these.</p>
 */
const MOVEMENT_TYPES: readonly VaultMovementType[] = Object.values(VaultMovementType);

const COLUMN_STORAGE_KEY = 'ks-vault-movement-cols';

/**
 * What a first visit shows, beyond the four the table cannot lose.
 *
 * <p>Why the row exists, where it came from, and what it earned — the three a jeweler reading a
 * drawer's history asks for without being asked. Cost and value are the working behind the gain, the
 * actor is an audit question, and a note is on a handful of rows: all off until wanted.</p>
 */
const DEFAULT_COLUMN_KEYS: readonly string[] = ['cause', 'source', 'profit'];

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
 * <p><b>Two layouts, because the two readings are different jobs.</b> At the counter the question is
 * "why is my drawer at this number" — scan down, find the row, tap through to the fiş. At a desk it is
 * an audit across a month. One card list served neither: on a desk it spent the full width on four
 * facts a row, aligned nothing into a column anyone could scan, and printed the date once per row
 * inside a run-on line. The phone keeps a list — rows cut into days so the date is a heading rather
 * than twenty-six repetitions — and the desk gets the house table.</p>
 *
 * <p><b>Nothing here sorts.</b> The server's order is a correctness constraint rather than a default:
 * {@link DrawerRow.balanceAfter} is computed down it, so a column header that re-ordered the rows
 * would leave every running balance describing a sequence no longer on screen. That is why no column
 * is `pSortableColumn` and why {@link groupByDay} cuts rather than groups.</p>
 *
 * <p>375 px: filters collapse into `app-filter-panel` — four controls in a bare row is the filter row
 * nobody reaches — then the balance strip, then the days.</p>
 */
@Component({
  selector: 'app-vault-movements',
  imports: [
    ButtonDirective,
    Card,
    DatePicker,
    DatePipe,
    EmptyState,
    Explain,
    FilterPanel,
    FineGramPipe,
    FloatLabel,
    FormsModule,
    GuideDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    PageHeader,
    RouterLink,
    Select,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './vault-movements.html',
})
export class VaultMovements {
  private readonly api = inject(VaultsService);
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly namer = inject(ValuableNamer);
  private readonly session = inject(SessionStore);
  private readonly storage = injectLocalStorage();
  protected readonly nav = inject(NavigationStore);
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

  /**
   * Where the back arrow lands when there is no history to step through.
   *
   * <p>Read off the kind rather than fixed, because this screen has two parents: a drawer is opened
   * from Kasam, an account from Banka Hesapları, and a fixed link strands whoever came from the other
   * one. `preferHistory` on the header means this is only ever the fallback — the deep link, the
   * refresh, the tab opened from a message.</p>
   */
  protected readonly backTo = computed(() =>
    this.vault()?.kind === 'Bank' ? '/bank/accounts' : '/my-vault',
  );

  /**
   * Where this vault stands, then what the page shows — "Avcılar · Hareketler".
   *
   * <p><b>A bank account stands in no branch</b>, so its `storeName` is null, and the header
   * concatenated that straight into the string: every account's ledger was titled
   * "null · Hareketler". Its kind is the answer the reader wanted there anyway — it says why there
   * is no branch to name.</p>
   */
  protected readonly subtitle = computed(() => {
    const vault = this.vault();

    if (vault === null) return '';

    const where = vault.kind === 'Bank' ? this.t('vault.bankAccount') : vault.storeName;

    return where ? `${where} · ${this.t('vault.movements')}` : this.t('vault.movements');
  });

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
   * <p>One reason left, and it is said out loud because a column that simply vanishes reads as a
   * bug. Picking a valuable is no longer one of them: every row now carries its own valuable's
   * balance, which is what the screen was built to answer and what it used to withhold from any
   * visit that did not first narrow the list — which was all of them.</p>
   */
  protected readonly balanceNote = computed(() =>
    this.criteria().movementType === null ? null : this.t('vaultMovements.typeFilterHidesBalance'),
  );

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
    toDrawerRows(this.movements.visibleItems(), { namer: this.namer, t: this.t }),
  );

  /** The same rows the table shows, cut into days — the phone's own structure. See `groupByDay`. */
  protected readonly days = computed(() => groupByDay(this.rows()));

  // ── What a phone row hides until it is asked ─────────────────────────

  /**
   * The one row a phone has opened, if any.
   *
   * <p>Everything the desk puts in a column is on the row here too, but folded: at 375 px a movement
   * carrying cost, value, gain, an actor and a note is six lines, and twenty-six of those is the wall
   * this screen was rewritten to remove. One at a time, because a reader opens a row to answer a
   * question about that row.</p>
   */
  private readonly openRowId = signal<number | null>(null);

  protected isRowOpen(id: number): boolean {
    return this.openRowId() === id;
  }

  protected toggleRow(id: number): void {
    this.openRowId.update((open) => (open === id ? null : id));
  }

  // ── Which columns the desk sees ──────────────────────────────────────
  // The four the table cannot lose — time, valuable, quantity, balance — are the ledger itself and
  // are not offered here. Everything else is the reader's call, remembered between visits.

  protected readonly selectedColumnKeys = signal<string[]>(this.loadColumnKeys());

  /**
   * Columns the server withholds from anyone but an admin.
   *
   * <p>`GetVaultMovementsQuery` nulls cost and the gain on it for a seller, and `toDrawerRows` drops
   * the whole trio when any of them is missing — so these three would tick on and stay blank. Not
   * offered at all, the way `product-list` does not offer a cost column: a column that can never fill
   * is a statement that something is being kept back, which is a leak of a different kind.</p>
   */
  private static readonly EarningsColumns: ReadonlySet<string> = new Set([
    'cost',
    'value',
    'profit',
  ]);

  private readonly allColumnOptions = computed(() => [
    { key: 'cause', label: this.t('vault.movementTypeLabel') },
    { key: 'source', label: this.t('vaultMovements.columnSource') },
    { key: 'actor', label: this.t('vaultMovements.columnActor') },
    { key: 'description', label: this.t('vault.description') },
    { key: 'cost', label: this.t('vaultMovements.cost') },
    { key: 'value', label: this.t('vaultMovements.value') },
    { key: 'profit', label: this.t('vaultMovements.profit') },
  ]);

  protected readonly columnOptions = computed(() =>
    this.allColumnOptions().filter(
      (c) => this.session.canSeeEarnings() || !VaultMovements.EarningsColumns.has(c.key),
    ),
  );

  /**
   * What is ticked, narrowed to what is offered.
   *
   * <p>Filtered rather than trusted: the selection comes back from storage, so a shared browser or a
   * demotion would otherwise keep drawing a column this reader is no longer offered.</p>
   */
  private readonly visibleColumnSet = computed(() => {
    const offered = new Set(this.columnOptions().map((c) => c.key));

    return new Set(this.selectedColumnKeys().filter((key) => offered.has(key)));
  });

  protected isColVisible(key: string): boolean {
    return this.visibleColumnSet().has(key);
  }

  /** Four fixed columns plus whatever is ticked — what `colspan` an empty row has to span. */
  protected readonly tableColspan = computed(() => 4 + this.visibleColumnSet().size);

  /** Replaces MultiSelect's `showToggleAll`, which Select does not provide. */
  protected selectAllColumns(): void {
    this.onColumnSelectionChange(this.columnOptions().map((c) => c.key));
  }

  protected onColumnSelectionChange(keys: string[]): void {
    this.selectedColumnKeys.set(keys);
    this.storage.set(COLUMN_STORAGE_KEY, JSON.stringify(keys));
  }

  private loadColumnKeys(): string[] {
    const saved = this.storage.get(COLUMN_STORAGE_KEY);
    if (!saved) return [...DEFAULT_COLUMN_KEYS];

    // The stored value is user-editable and can outlive a column-set change, so a bad parse falls
    // back rather than throwing. `storage` already absorbs storage-level failures; JSON is ours.
    try {
      const parsed: unknown = JSON.parse(saved);

      return Array.isArray(parsed) && parsed.every((k) => typeof k === 'string')
        ? (parsed as string[])
        : [...DEFAULT_COLUMN_KEYS];
    } catch {
      return [...DEFAULT_COLUMN_KEYS];
    }
  }

  constructor() {
    // Accumulating on a phone, paged on a desk — the same split every other list in the app makes.
    // A paginator on a phone pages the history rather than the page, and infinite scroll on a desk
    // gives a reader auditing a month no way to say where they are.
    this.movements
      // Twenty-five, not the app-wide ten. A drawer's history is read as a run — "where did this
      // balance come from" is answered by walking rows, and ten of them is two movements of a
      // multi-line fiş and a page break.
      .withPageSize(25)
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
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
