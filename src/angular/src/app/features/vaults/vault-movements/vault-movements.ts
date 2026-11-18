import { DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  ElementRef,
  inject,
  input,
  LOCALE_ID,
  numberAttribute,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type { GetTransactionsParams, ValuableRefDto, VaultTransactionDto } from '@core/api/models';
// Value import, not `import type`: Orval emits the enum as a runtime const beside the type, and the
// filter list is read off it.
import { VaultMovementType } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import {
  ConfirmDialogHelper,
  InfiniteScroll,
  TableState,
  TableStateDirective,
  ViewportFit,
} from '@core/ui';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import {
  EmptyState,
  Explain,
  FilterPanel,
  GuideDrawer,
  InfiniteScrollFooter,
  LoadError,
  PageHeader,
  ProfitAmounts,
} from '@shared/ui';
import { LegCode } from '@shared/legs/leg-code';
import { LegNotes } from '@shared/legs/leg-notes';
import { formatDay } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import { GoldCoinCatalog, ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Paginator } from 'primeng/paginator';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { VaultMovementDialog } from '../vault-movement-dialog/vault-movement-dialog';
import {
  groupByDay,
  toTransactionRows,
  type HandTypedEntry,
  type TransactionRow,
} from './transaction-rows';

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
 * The two orders a drawer's history reads in — the server's own `OrderBy` values
 * (`GetVaultTransactionsQuery.NewestFirst` / `OldestFirst`), which it refuses anything else than.
 */
type TransactionOrder = 'occurredAt desc' | 'occurredAt asc';

const NEWEST_FIRST: TransactionOrder = 'occurredAt desc';

/**
 * Transactions a page: what a phone asks for at a time and what a desk opens on. A fiş is several rows
 * on a desk and a tall card on a phone, so ten blocks is already a screenful or two.
 */
const PAGE_SIZE = 10;

/** What a desk may switch to. The server refuses more than 50 a page. */
const PAGE_SIZES: readonly number[] = [PAGE_SIZE, 25, 50];

/**
 * Which drawers the three history reads cover — the route's vault, or what the filters name. The
 * server's own pair (`VaultScope`): a vault by id, or one store's drawers, or neither, which is every
 * drawer the reader may work.
 */
type Scope = Pick<GetTransactionsParams, 'VaultId' | 'StoreId'>;

/**
 * The scope a set of criteria names: the route's vault when there is one, else the kasa the filters
 * name, else the store, else every drawer. A pure function of what it is given, so the page's
 * request reads its scope from the very snapshot it reads the other filters from.
 */
function scopeOf(
  id: number | undefined,
  { vaultId, storeId }: { vaultId?: number | null; storeId?: number | null },
): Scope {
  if (id !== undefined) return { VaultId: id };

  if (vaultId != null) return { VaultId: vaultId };

  return storeId != null ? { StoreId: storeId } : {};
}

/** A route param that may be absent: one vault's history carries its id, the history of all carries none. */
function optionalNumber(value: unknown): number | undefined {
  return value === undefined || value === null || value === '' ? undefined : numberAttribute(value);
}

/**
 * ⭐ The history of a drawer, a transaction at a time — and, for a single valuable, what the drawer
 * holds of it now. With no vault in the route it is the history of **every drawer the reader may
 * work** ("Tüm Kasalar"), narrowed by store or by kasa from the filter panel.
 *
 * <p><b>The transaction is the unit.</b> A fiş, a transfer, a cari entry or a hand-typed row arrives
 * with all its legs, paged, filtered and sorted on the server so a transaction is never split across
 * two pages and a filter never shows half of one. A phone draws each as a card; a desk draws its legs
 * as rows under one merged "Hareket No" cell that carries the number, the kind, the time and — for a
 * reader the server lets see it — the fiş's işlem kârı.</p>
 *
 * <p><b>The blocks are projected, not computed in the template.</b> `transaction-rows.ts` decides the
 * kind label, the route, the signed quantities and the has totals; the legs are the fiş screen's own
 * rows, and the profit is the fiş's stored figure through `ProfitAmounts`. The template binds
 * fields.</p>
 *
 * <p><b>Order is the server's, and chosen in the filter panel.</b> No column is sortable: a header
 * that re-ordered rows would pull a transaction's legs apart, and "newest or oldest first" is the only
 * order the history has.</p>
 *
 * <p>375 px: filters collapse into `app-filter-panel`, then the "şu an kasada" strip for a picked
 * valuable, then the days of cards, fetched a page at a time as the reader scrolls.</p>
 *
 * <p><b>The history of all of them is the same screen, read-only.</b> Every block carries its own
 * drawer, so a transfer is two blocks with one number — each in its drawer's ledger, with that
 * drawer's balance — and a column says which drawer a block is of. Nothing here is written: a new
 * entry, a correction and an undo need one drawer, and the name of the drawer on each block opens its
 * own history, where they live. Changing the store or the kasa starts the valuable and the person
 * over, since both pickers are read for the scope.</p>
 *
 * <p><b>A hand-typed entry typed wrong is put right here.</b> "Düzelt" opens the entry dialog on it and
 * saves the right entry in its place; "İptal et" takes it back. Neither edits the ledger — the wrong
 * entry stays, marked "İptal". Only on a hand-typed entry: a fiş, a transfer and a collection are undone
 * where they were made. Offered to whoever may type into this drawer, which is everyone who can open
 * an active one here — the server asks again either way.</p>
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
    FloatLabel,
    GuideDrawer,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LegCode,
    LegNotes,
    LoadError,
    NgTemplateOutlet,
    PageHeader,
    ProfitAmounts,
    RouterLink,
    Select,
    SIGNAL_FORM,
    Paginator,
    TableModule,
    TableStateDirective,
    Tag,
    VaultMovementDialog,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './vault-movements.html',
  host: { class: 'block' },
})
export class VaultMovements {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(VaultsService);
  private readonly namer = inject(ValuableNamer);
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly locale = inject(LOCALE_ID);
  private readonly session = inject(SessionStore);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly movements = inject(TableState<VaultTransactionDto>);
  protected readonly t = injectT();
  // A copy: the paginator's input is typed as a mutable array, and it never writes to it.
  protected readonly pageSizes = [...PAGE_SIZES];

  /**
   * From the route — a string there, so `optionalNumber`. Absent on `/my-vault/all`, which is the
   * history of every drawer the reader may work.
   */
  readonly id = input<number | undefined, unknown>(undefined, { transform: optionalNumber });

  /** The history of every drawer the reader may work, not of one. */
  protected readonly isAll = computed(() => this.id() === undefined);

  // ── The drawer ───────────────────────────────────────────────────────

  // Not suppressed, unlike the history below: this has no inline error state, so the toast is its
  // only report. Idle on the history of all of them, which has no one drawer to read.
  private readonly vaultResource = rxResource({
    params: () => {
      const id = this.id();

      return id === undefined ? undefined : { id };
    },
    stream: ({ params }) => this.api.getVaultSummary(params.id),
  });

  protected readonly vault = valueOr(this.vaultResource, null);

  /**
   * Whether this drawer or account takes an entry here — a new one, a correction or an undo. A closed
   * one takes no more movements, undo lines included; reading it is all it is for. Nothing else is
   * asked: whoever may open a drawer's history here may write to it, and the server asks again.
   * The history of all of them has no one drawer to write to, so it is never true there.
   */
  protected readonly canWrite = computed(() => this.vault()?.isActive === true);

  /**
   * The entry "Düzelt" opened the dialog on, or null for a new one. Kept after the dialog closes, so
   * the closing frame is unchanged.
   */
  protected readonly correcting = signal<HandTypedEntry | null>(null);

  protected readonly entryOpen = signal(false);

  /**
   * The label beside the "+" from `lg`, the width where it fits beside a vault's name — below it the
   * button is its icon and its `aria-label`, as the product list's are.
   */
  protected readonly actionLabelsVisible = mediaQuerySignal(BREAKPOINT.atLeastLg);

  /** An empty history says which it is — a drawer's, an account's, or the kasas'. */
  protected readonly noMovementsKey = computed(() => {
    if (this.isAll()) return 'vaultMovements.noMovementsAll';

    return this.vault()?.kind === 'Bank' ? 'bankAccount.noMovements' : 'vault.noMovements';
  });

  /**
   * Where the back arrow lands when there is no history to step through.
   *
   * <p>Read off the kind rather than fixed, because this screen has two parents: a drawer is opened
   * from Kasa, an account from Banka Hesapları, and a fixed link strands whoever came from the other
   * one. `preferHistory` on the header means this is only ever the fallback — the deep link, the
   * refresh, the tab opened from a message.</p>
   */
  protected readonly backTo = computed(() =>
    this.vault()?.kind === 'Bank' ? '/bank/accounts' : '/my-vault',
  );

  /** The drawer's name, or — over the history of all of them — what it is. */
  protected readonly title = computed(() =>
    this.isAll()
      ? this.t('vaultMovements.allTitle')
      : (this.vault()?.name ?? this.t('vault.movements')),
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
    if (this.isAll()) return this.t('vault.movements');

    const vault = this.vault();

    if (vault === null) return '';

    const where = vault.kind === 'Bank' ? this.t('vault.bankAccount') : vault.storeName;

    return where ? `${where} · ${this.t('vault.movements')}` : this.t('vault.movements');
  });

  /**
   * Whether the has figures have a column on a desk.
   *
   * <p>The payload is the boundary — a seller's legs carry no has value and its fişler no profit —
   * so this only keeps an always-empty column off a seller's table. Read off the same role
   * `EarningsConfidentiality` reads, so the two cannot disagree about who sees it.</p>
   */
  protected readonly canSeeFine = this.session.canSeeEarnings;

  /**
   * The money and has columns, only while a row on this page has something to put in them. A drawer
   * entry — "18K Etiketsiz Mamul 5.500 gr" — has neither, and two wide empty columns beside the one
   * figure that matters read as a table with something missing.
   */
  protected readonly showsAmount = computed(() =>
    this.transactions().some((row) => row.legs.some((leg) => leg.amount)),
  );

  /** The drawer's column: only where the history covers several — one drawer's names it in the title. */
  protected readonly showsVault = this.isAll;

  /** The balance column, while some line on this page has one to show. */
  protected readonly showsBalance = computed(() =>
    this.transactions().some((row) => row.legs.some((leg) => leg.balanceAfter !== null)),
  );

  protected readonly showsFine = computed(
    () => this.canSeeFine() && this.transactions().some((row) => row.legs.some((leg) => leg.fine)),
  );

  /** The note column: a note, a fiş's profit or its two sides on some row of this page. */
  protected readonly showsNote = computed(() =>
    this.transactions().some((row) => row.note || row.profit || row.totals),
  );

  /** The undo pair's column: only for a reader who may write, and a page with a hand-typed entry. */
  protected readonly showsActions = computed(
    () => this.canWrite() && this.transactions().some((row) => row.entry),
  );

  /**
   * What every merged cell of the desk table wears: its padding and its rules. PrimeNG's theme
   * styles a body's `td` and nothing else, and five of these are row headers (`th`), so each cell
   * carries by hand what the theme would have given it — the table's own rule colour on the left
   * too, which `showGridlines` draws for data cells only — with a heavier rule on top where a
   * transaction begins. One whole string, so Tailwind's scanner sees every class in it; a cell adds
   * its own alignment and weight beside it.
   */
  protected readonly mergedCell =
    'border-(--p-datatable-body-cell-border-color) border-t-2 border-b border-l px-3.5 py-2 align-top';

  /** How many columns the desk table has now — what an empty row spans. */
  protected readonly columnCount = computed(
    () =>
      6 +
      [
        this.showsVault(),
        this.showsNote(),
        this.showsAmount(),
        this.showsFine(),
        this.showsBalance(),
        this.showsActions(),
      ].filter(Boolean).length,
  );

  /**
   * The guide's topics, in reading order. The işlem kârı topic explains figures a seller's payload
   * does not carry, so it is left out rather than describing something that is not there.
   */
  protected readonly guideSections = computed(() => [
    // What the history of several drawers means — two blocks for a transfer, each drawer's own balance
    // — is the first thing to say there; the hand-typed topic describes buttons it does not have.
    ...(this.isAll() ? ['scope'] : []),
    'balance',
    ...(this.isAll() ? [] : ['handTyped']),
    ...(this.session.canSeeEarnings() ? ['profit'] : []),
  ]);

  /** The letters a Hareket No can lead with — the guide spells each one out, as a tag like the table's. */
  protected readonly numberLetters = ['M', 'T', 'S', 'C', 'A', 'E'] as const;

  /** The letters a line leads with, by the key of their name — `legs.code.*` and `legs.codeName.*`. */
  protected readonly legCodes = [
    'cashIn',
    'cashOut',
    'cardIn',
    'goldIn',
    'goldOut',
    'coinIn',
    'coinOut',
    'barIn',
    'barOut',
    'jewelleryIn',
    'jewelleryOut',
    'productOut',
    'transferIn',
    'receivableIn',
    'payableOut',
  ] as const;

  // ── Which drawers the pickers are read for ──────────────────────────

  /**
   * The drawers' own names, for the store and the kasa filters — read only on the history of all of
   * them, which is the one that picks among drawers. What the reader may work is the server's answer
   * (`GetMyVaults`), so a seller is offered their own kasas and nothing else.
   */
  private readonly myVaultsResource = rxResource({
    params: () => (this.isAll() ? {} : undefined),
    stream: () => this.api.getMyVaults(),
  });

  private readonly myVaults = valueOr(this.myVaultsResource, []);

  /** The stores those drawers stand in, A–Z. A bank account stands in none and is not here. */
  protected readonly storeOptions = computed(() => {
    const stores = new Map<number, string>();

    for (const vault of this.myVaults()) {
      if (vault.storeId != null && vault.storeName) stores.set(vault.storeId, vault.storeName);
    }

    return [...stores]
      .map(([value, label]) => ({ value, label }))
      .sort((a, b) => a.label.localeCompare(b.label, this.locale));
  });

  /** The kasas of the store picked, or all of them while none is. */
  protected readonly vaultOptions = computed(() => {
    const store = this.criteria().storeId;

    return this.myVaults()
      .filter((vault) => store === null || vault.storeId === store)
      .map((vault) => ({ value: vault.id, label: vault.name }));
  });

  /** A filter with one thing to choose is no filter: a seller with one kasa is not offered it. */
  protected readonly showsStoreFilter = computed(
    () => this.isAll() && this.storeOptions().length > 1,
  );

  protected readonly showsVaultFilter = computed(() => this.isAll() && this.myVaults().length > 1);

  /**
   * What the two pickers are read for: the route's vault — or, on the history of all of them, what the
   * filters name. The pickers read it live, so they follow a pick at once; the history itself reads
   * the same scope off the debounced snapshot it reads every other filter from (`scopeOf`), so a
   * store and the valuable it clears arrive in one request and never as a store with the old valuable.
   *
   * <p>Equal by value: the criteria signal changes on every keystroke in the number box, and a new
   * object here would read both pickers again each time.</p>
   */
  private readonly scope = computed<Scope>(() => scopeOf(this.id(), this.criteria()), {
    equal: (a, b) => a.VaultId === b.VaultId && a.StoreId === b.StoreId,
  });

  // ── Which valuables the drawers have ever held ───────────────────────

  private readonly assetsResource = rxResource({
    params: () => this.scope(),
    stream: ({ params }) => this.api.getVaultAssets(params),
  });

  /** Hoisted to a field: `valueOr` builds a computed, and calling it inside another rebuilds one. */
  protected readonly assets = valueOr(this.assetsResource, []);

  private readonly assetByKey = computed(
    () => new Map(this.assets().map((a) => [a.asset.assetKey, a])),
  );

  /**
   * The picked valuable's row in the option list, for what the drawers hold of it.
   *
   * <p>Null while the list is still in flight even though a valuable is picked. Only the strip reads
   * this: the request carries the valuable itself, read off the criteria, so it never waits for the
   * list and never re-asks when the list changes under it.</p>
   */
  private readonly selectedAsset = computed(() => {
    const key = this.criteria().asset?.assetKey;

    return key ? (this.assetByKey().get(key) ?? null) : null;
  });

  /**
   * What the drawer holds of it right now, named and counted — or null while nothing is picked. Over
   * several drawers it is what they hold of it together.
   *
   * <p>Named here rather than in the template: naming a valuable and counting it in its own unit are
   * `ValuableNamer`'s decisions, and a template that calls it re-asks on every change-detection
   * pass.</p>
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

  /**
   * The value of an option is the valuable itself, not its key: the criteria then hold the four
   * columns the server filters by, and the request is a pure function of them. The select tells two
   * of them apart by `assetKey` (`dataKey`).
   */
  protected readonly assetOptions = computed(() =>
    this.assets().map((asset) => ({
      value: asset.asset,
      // The balance rides in the label: a valuable that has emptied reads "Çeyrek Altın · 0 adet",
      // which is the row somebody hunting "nereye gitti" is looking for.
      label: `${this.namer.label(asset.asset)} · ${this.namer.quantity(asset.asset, asset.quantity)}`,
    })),
  );

  // ── Who recorded movements on these drawers ──────────────────────────

  private readonly actorsResource = rxResource({
    params: () => this.scope(),
    stream: ({ params }) => this.api.getVaultActors(params),
  });

  /** Hoisted to a field, like {@link assets}. */
  protected readonly actors = valueOr(this.actorsResource, []);

  /**
   * Everyone the ledger names on this drawer — one who has left included, which is why this is read
   * off the history and not off the drawer's users. A–Z in the reader's own language.
   */
  protected readonly actorOptions = computed(() =>
    this.actors()
      .map((actor) => ({ value: actor.id, label: actor.fullName }))
      .sort((a, b) => a.label.localeCompare(b.label, this.locale)),
  );

  /** The strip's first words: one drawer's, or the kasas'. */
  protected readonly balanceNowKey = computed(() =>
    this.isAll() ? 'vaultMovements.balanceNowAll' : 'vaultMovements.balanceNow',
  );

  protected readonly typeOptions = computed(() =>
    labelledOptions(this.t, MOVEMENT_TYPES, 'vault.movementType'),
  );

  // ── Filters and order ────────────────────────────────────────────────

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one visit's dates alias the next one's.
  private static defaults() {
    return {
      // What a customer, a slip or a colleague reads out: "T14", "A21", "2026-00123". Server-matched.
      number: '',
      // Only the history of all of them offers these two; one drawer's leaves them null.
      storeId: null as number | null,
      vaultId: null as number | null,
      asset: null as ValuableRefDto | null,
      movementType: null as VaultMovementType | null,
      actorId: null as number | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(VaultMovements.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  /**
   * Newest or oldest first.
   *
   * <p><b>Beside the criteria, not in them.</b> It always has a value, and the filter panel counts
   * every non-empty criterion as an active filter — so a sort in the model would light the badge and
   * the clear button on a screen nobody has narrowed. Read inside `params`, so a change still restarts
   * the list at page one; reset by `clear` with the filters.</p>
   *
   * <p>Bound through its own Signal Form rather than `ngModel`: the control sits inside the filter
   * `<form>`, and `FormsModule` would attach its own `NgForm` to that element beside `FormRoot`.</p>
   */
  private readonly order = signal<TransactionOrder>(NEWEST_FIRST);

  protected readonly orderForm = form(this.order);

  protected readonly orderOptions = computed(() => [
    { value: NEWEST_FIRST, label: this.t('vaultMovements.order.newestFirst') },
    { value: 'occurredAt asc', label: this.t('vaultMovements.order.oldestFirst') },
  ]);

  /**
   * The rows already drawn, per transaction — kept across "load more" (see `toTransactionRows`).
   *
   * <p>A fresh map whenever something a row is drawn from changes besides the transaction itself: the
   * coin catalog, which names every coin. The drawer is not one — each transaction carries its own,
   * which decides every leg's place — and the locale and the language are fixed for the tab
   * (switching reloads), and what the reader may see arrives in each transaction's own payload.</p>
   */
  private readonly drawn = computed(() => {
    this.catalog.byId();

    return new WeakMap<VaultTransactionDto, TransactionRow>();
  });

  /**
   * The page as the screen draws it — every decision already made. See `transaction-rows.ts`.
   *
   * <p>A `computed` over the page (or, on a phone, everything scrolled so far) rather than methods
   * the template calls per leg: those would re-run on every change-detection pass and could not be
   * tested without rendering the screen. Only a transaction not drawn before is drawn — a phone that
   * has scrolled ten pages draws the eleventh, not all eleven.</p>
   */
  protected readonly transactions = computed(() =>
    toTransactionRows(
      this.movements.visibleItems(),
      { locale: this.locale, namer: this.namer, t: this.t },
      this.drawn(),
    ),
  );

  /**
   * The desk table's rows: one per leg, each carrying the transaction it belongs to and whether that
   * transaction is an odd one on the page (the stripe — by transaction, never by row, so a block's legs
   * share one tone and its merged cells sit on it whole), so the table's
   * own row-group merge can span a transaction's first cells over its legs. `value` stays the page the
   * server cut — counting, paging and rows-per-page are the server's, by transaction.
   */
  protected readonly legItems = computed(() =>
    this.transactions().flatMap((row, block) =>
      row.legs.map((leg) => ({ row, leg, tinted: block % 2 === 1 })),
    ),
  );

  /** The same blocks cut into days — the phone's headings. See `groupByDay`. */
  protected readonly days = computed(() => groupByDay(this.transactions()));

  /**
   * Opens the entry dialog for a new entry — how money that no fiş, transfer or collection brought
   * reaches a bank account at all, starting with the balance it already had.
   */
  protected record(): void {
    this.correcting.set(null);
    this.entryOpen.set(true);
  }

  /** Opens the entry dialog on a wrong entry; saving replaces it. */
  protected correct(entry: HandTypedEntry): void {
    this.correcting.set(entry);
    this.entryOpen.set(true);
  }

  /**
   * Takes a hand-typed entry back, behind a confirmation — the fiş screen's cancel, for an entry.
   *
   * <p>Through `ConfirmDialogHelper`, which owns the dialog, the in-flight lock and the success toast,
   * so a refusal — a drawer that has since spent what the entry put in — surfaces through the
   * interceptor like every other.</p>
   */
  protected cancel(entry: HandTypedEntry): void {
    const vaultId = this.id();

    // Offered only on one drawer's history, which has an id; the history of all of them has no undo.
    if (vaultId === undefined) return;

    this.confirm.confirmCancel(
      () =>
        this.api.cancelEntry(vaultId, entry.transactionId, {
          vaultId,
          transactionId: entry.transactionId,
          reason: null,
        }),
      {
        header: this.t('vaultMovements.cancelEntry.title'),
        message: this.t('vaultMovements.cancelEntry.confirm', { number: entry.number }),
        successMessage: this.t('vaultMovements.cancelEntry.done', { number: entry.number }),
        acceptLabel: this.t('vaultMovements.cancelEntry.accept'),
        onSuccess: () => this.reloadAll(),
      },
    );
  }

  /**
   * The store changed: the kasa is cleared, since it may stand in another, and so are the valuable
   * and the person — both pickers are read for the scope, and a choice from the last one may not be in
   * the next. Beside the field's own write, never instead of it: this clears only what depends on it.
   */
  protected onStoreChange(): void {
    this.criteria.update((c) => ({ ...c, vaultId: null, asset: null, actorId: null }));
  }

  /** The kasa changed: the valuable and the person start over, for the same reason. */
  protected onVaultChange(): void {
    this.criteria.update((c) => ({ ...c, asset: null, actorId: null }));
  }

  /**
   * Everything an undo moves: the history, the drawer the dialog caps a withdrawal by, and the
   * valuables the filter lists with their balances.
   */
  protected reloadAll(): void {
    this.movements.refresh();
    this.vaultResource.reload();
    this.assetsResource.reload();
  }

  constructor() {
    // Accumulating on a phone, paged on a desk — the same split every other list in the app makes.
    // A paginator on a phone pages the history rather than the page, and infinite scroll on a desk
    // gives a reader auditing a month no way to say where they are.
    this.movements
      .withPageSize(PAGE_SIZE)
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.criteria,
        clear: () => {
          this.criteria.set(VaultMovements.defaults());
          this.order.set(NEWEST_FIRST);
        },
        params: (filters, page): GetTransactionsParams => {
          const picked = filters.asset;

          return {
            ...page,
            ...scopeOf(this.id(), filters),
            OrderBy: this.order(),
            Number: filters.number?.trim() || undefined,
            MovementType: filters.movementType ?? undefined,
            ActorId: filters.actorId ?? undefined,
            From: formatDay(filters.from),
            To: formatDay(filters.to),
            AssetKind: picked?.kind,
            AssetCurrency: picked?.currency ?? undefined,
            // `Karat` binds on the query string through `Enum.TryParse`, which never sees the JSON
            // name "14K" — it wants the numeric value. Same helper the product list uses.
            AssetPurity: toKaratQueryValue(picked?.purity ?? null),
            AssetGoldCoinId: picked?.goldCoinId ?? undefined,
          };
        },
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getTransactions(params, suppressErrors()),
      });
  }
}
