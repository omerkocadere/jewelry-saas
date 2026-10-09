import { DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  numberAttribute,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type { GetTransactionsParams, VaultTransactionDto } from '@core/api/models';
// Value import, not `import type`: Orval emits the enum as a runtime const beside the type, and the
// filter list is read off it.
import { VaultMovementType } from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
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
import { LegNotes } from '@shared/legs/leg-notes';
import { formatDay } from '@shared/utils/date-range';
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
import { Tooltip } from 'primeng/tooltip';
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
 * ⭐ One drawer's history, a transaction at a time — and, for a single valuable, what the drawer
 * holds of it now.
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
    Tooltip,
    VaultMovementDialog,
  ],
  providers: [TableState],
  templateUrl: './vault-movements.html',
})
export class VaultMovements {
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

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  // ── The drawer ───────────────────────────────────────────────────────

  // Not suppressed, unlike the history below: this has no inline error state, so the toast is its
  // only report.
  private readonly vaultResource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getVaultSummary(params.id),
  });

  protected readonly vault = valueOr(this.vaultResource, null);

  /**
   * Whether this drawer or account takes an entry here — a new one, a correction or an undo. A closed
   * one takes no more movements, undo lines included; reading it is all it is for. Nothing else is
   * asked: whoever may open a drawer's history here may write to it, and the server asks again.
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

  /** An empty history says which it is — a drawer's, or an account's. */
  protected readonly noMovementsKey = computed(() =>
    this.vault()?.kind === 'Bank' ? 'bankAccount.noMovements' : 'vault.noMovements',
  );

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

  /** How many columns the desk table has now — what an empty row spans. */
  protected readonly columnCount = computed(
    () =>
      6 +
      [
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
    'balance',
    'handTyped',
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

  protected readonly assetOptions = computed(() =>
    this.assets().map((asset) => ({
      value: asset.asset.assetKey,
      // The balance rides in the label: a valuable that has emptied reads "Çeyrek Altın · 0 adet",
      // which is the row somebody hunting "nereye gitti" is looking for.
      label: `${this.namer.label(asset.asset)} · ${this.namer.quantity(asset.asset, asset.quantity)}`,
    })),
  );

  // ── Who recorded movements on this drawer ────────────────────────────

  private readonly actorsResource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getVaultActors(params.id),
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

  protected readonly typeOptions = computed(() =>
    MOVEMENT_TYPES.map((value) => ({ value, label: this.t(`vault.movementType.${value}`) })),
  );

  // ── Filters and order ────────────────────────────────────────────────

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one visit's dates alias the next one's.
  private static defaults() {
    return {
      // What a customer, a slip or a colleague reads out: "T14", "A21", "2026-00123". Server-matched.
      number: '',
      assetKey: null as string | null,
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
   * drawer, which decides every leg's place, and the coin catalog, which names every coin. The locale
   * and the language are fixed for the tab (switching reloads), and what the reader may see arrives in
   * each transaction's own payload.</p>
   */
  private readonly drawn = computed(() => {
    this.id();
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
      { vaultId: this.id(), locale: this.locale, namer: this.namer, t: this.t },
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
        params: (filters, page): GetTransactionsParams | undefined => {
          const picked = filters.assetKey ? this.assetByKey().get(filters.assetKey) : undefined;

          // A valuable is chosen and the option list has not arrived. `undefined` — and only undefined
          // — means "fetch nothing"; returning the params without the asset keys would list the whole
          // drawer under a filter the user can see is set.
          if (filters.assetKey && !picked) return undefined;

          return {
            ...page,
            OrderBy: this.order(),
            Number: filters.number?.trim() || undefined,
            MovementType: filters.movementType ?? undefined,
            ActorId: filters.actorId ?? undefined,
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
        fetch: (params) => this.api.getTransactions(this.id(), params, suppressErrors()),
      });
  }
}
