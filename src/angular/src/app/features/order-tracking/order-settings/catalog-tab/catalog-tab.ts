import { NgTemplateOutlet } from '@angular/common';
import {
  afterNextRender,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import type {
  CatalogFulfilment,
  CatalogProductDto,
  GetOrderCatalogParams,
  OrderTrackingSetupDto,
  PaginatedListOfCatalogProductDto,
  ProductGroupDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { InfiniteScroll, runBusy, TableState, TableStateDirective, ToastHelper } from '@core/ui';
import { heldValue } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import {
  EmptyState,
  Explain,
  FilterPanel,
  ImagePreview,
  InfiniteScrollFooter,
  LoadError,
} from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { forkJoin, lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Checkbox } from 'primeng/checkbox';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { TableModule } from 'primeng/table';
import { FULFILMENTS } from '../../order-labels';

const PAGE_SIZE = 25;

/**
 * How wide the tab must be for the products to be a table: five columns of controls need about this much
 * room. Measured on the tab, never on the window — the open sidebar takes ~224 px of it.
 */
const TABLE_MIN_WIDTH = 1040;

type CatalogView = 'all' | 'missing';
type CatalogPatch = Partial<Pick<CatalogProductDto, 'kindId' | 'groupIds' | 'fulfilment'>>;

/**
 * The web shop's products, each given what the tenant's sheet wrote beside it by hand on every order: its
 * kind, its groups and stock or drawing. Set once here, every order of the product carries it.
 *
 * <p>The tab is a work list, so it says how far along the work is: "37 / 49 ürün hazır", and the products
 * still missing something are one tap away. A product is <i>ready</i> once it has a kind and stock-or-drawing
 * (the server's own definition: <code>UnclassifiedOnly</code>); the group is optional. Only products the tenant
 * still sells count: a retired one never needs filing.</p>
 *
 * <p>Each choice saves as it is made, and the row stays where it is — it is not re-read, so a product that has
 * just become ready does not slide out from under the cursor when the "missing" view is on. The next read
 * (another page, another filter, a bulk apply) shows what is stored. Fourteen necklaces of one group are
 * ticked and classified at once from the bar pinned to the foot of the screen.</p>
 *
 * <p>A table where the tab is wide, cards where it is narrow, both drawn from the same cell templates. The table
 * pages as every table here does; the cards scroll, each screenful added under the last.</p>
 */
@Component({
  selector: 'app-catalog-tab',
  imports: [
    ButtonDirective,
    Checkbox,
    EmptyState,
    Explain,
    FilterPanel,
    FloatLabel,
    FormsModule,
    IconField,
    ImagePreview,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    Message,
    NgTemplateOutlet,
    ProgressBar,
    Select,
    SelectButton,
    SIGNAL_FORM,
    Skeleton,
    TableModule,
    TableStateDirective,
    Tag,
  ],
  providers: [TableState],
  host: { class: '@container block' },
  templateUrl: './catalog-tab.html',
})
export class CatalogTab {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();
  protected readonly table = inject(
    TableState<CatalogProductDto, PaginatedListOfCatalogProductDto>,
  );

  readonly setup = input.required<OrderTrackingSetupDto>();

  /** The tab to open when the work cannot go on here: the kinds a product is given, the read of the products. */
  readonly openTab = output<'kinds' | 'sync'>();

  protected readonly kinds = computed(() => this.setup().kinds);
  protected readonly fulfilmentOptions = computed(() =>
    labelledOptions(this.t, FULFILMENTS, 'orderTracking.fulfilment'),
  );

  /** Group names for a closed list: "Eş, Aile". */
  protected groupNames(ids: readonly number[] | null | undefined): string {
    const names = new Map(
      this.kinds()
        .flatMap((k) => k.groups)
        .map((g) => [g.id, g.name]),
    );
    return (ids ?? [])
      .map((id) => names.get(id) ?? '')
      .filter(Boolean)
      .join(', ');
  }

  /** The groups a product of this kind may sit in: that kind's own. */
  protected groupsOf(kindId: number | null): ProductGroupDto[] {
    return this.kinds().find((kind) => kind.id === kindId)?.groups ?? [];
  }

  /** What a product still lacks to be ready: its words on the screen, `null` when nothing. */
  protected missing(product: CatalogProductDto): 'both' | 'kind' | 'fulfilment' | null {
    const noKind = product.kindId === null;
    const noFulfilment = product.fulfilment === null;
    if (noKind && noFulfilment) return 'both';
    if (noKind) return 'kind';
    return noFulfilment ? 'fulfilment' : null;
  }

  /** The group box's name on a card: what it is, or — while it cannot be filled — why not. */
  protected groupLabel(product: CatalogProductDto): string {
    if (product.kindId === null) return this.t('orderTracking.catalog.groupNeedsKind');
    return this.t(
      this.groupsOf(product.kindId).length
        ? 'orderTracking.catalog.col.group'
        : 'orderTracking.catalog.noGroups',
    );
  }

  protected variantNames(product: CatalogProductDto): string {
    return product.variants.map((variant) => variant.name).join(', ');
  }

  // ── where the work stands ────────────────────────────────────────────────

  private readonly countsTick = signal(0);

  /**
   * How many products the tenant sells and how many of them are still missing something — two one-row reads,
   * for their totals. Asked again after every change, so the figure is the server's, never a running tally.
   */
  private readonly countsResource = rxResource({
    params: () => this.countsTick(),
    stream: () =>
      forkJoin({
        sold: this.api.getOrderCatalog(
          { ActiveOnly: true, PageNumber: 1, PageSize: 1 },
          suppressErrors(),
        ),
        missing: this.api.getOrderCatalog(
          { ActiveOnly: true, UnclassifiedOnly: true, PageNumber: 1, PageSize: 1 },
          suppressErrors(),
        ),
      }),
  });
  private readonly counts = heldValue(this.countsResource);

  protected readonly total = computed(() => this.counts()?.sold.totalCount ?? 0);
  protected readonly missingCount = computed(() => this.counts()?.missing.totalCount ?? 0);
  protected readonly readyCount = computed(() => this.total() - this.missingCount());
  protected readonly percent = computed(() =>
    this.total() ? Math.round((this.readyCount() / this.total()) * 100) : 0,
  );
  /** Counted at least once — before that "0 / 0" would be a lie, not a state. */
  protected readonly counted = computed(() => this.counts() !== undefined);

  // ── the question ─────────────────────────────────────────────────────────

  private static noFilters() {
    return { search: '', kindId: null as number | null, view: 'all' as CatalogView };
  }

  /**
   * The search, the kind and the work-list switch. "Only the missing ones" is a filter here, not a tab: it is
   * counted on the panel's badge and "clear" lets go of it, since what it narrows to is the same products.
   */
  private readonly criteria = signal(CatalogTab.noFilters());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly viewOptions = computed(() => [
    { value: 'all' as const, label: this.t('orderTracking.catalog.view.all') },
    {
      value: 'missing' as const,
      label: this.t('orderTracking.catalog.view.missing', { count: this.missingCount() }),
    },
  ]);

  protected readonly failed = computed(() => this.table.viewFailed());
  /** A filter is on, so an empty list may only mean "nothing matches" — and can be cleared. */
  protected readonly filtered = computed(() => this.table.activeFilterCount() > 0);

  protected showMissing(): void {
    this.criteria.update((criteria) => ({ ...criteria, view: 'missing' }));
  }

  /** The panel's refresh reads the rows again; the figures above them are asked with it. */
  protected recount(): void {
    this.countsTick.update((tick) => tick + 1);
  }

  // ── the rows ─────────────────────────────────────────────────────────────

  /**
   * What the tenant has just changed on a row, drawn over the row as it was read: what is stored, since each change
   * is saved first. A page read afterwards brings the same values, so a scroll adding a screenful or a page turn
   * leaves it be. It is dropped when the question asked changes — not at each keystroke, which the table waits
   * out — and for the rows a bulk apply has just rewritten.
   */
  private readonly edits = linkedSignal<unknown, ReadonlyMap<number, CatalogPatch>>({
    source: this.table.appliedCriteria,
    computation: () => new Map(),
  });

  /** The rows on screen — the page on a table, every screenful read so far on the cards. */
  protected readonly rows = computed(() => {
    const edits = this.edits();
    return this.table
      .visibleItems()
      .map((p) => (edits.has(p.id) ? { ...p, ...edits.get(p.id) } : p));
  });

  protected readonly saving = signal<number | null>(null);

  protected async save(product: CatalogProductDto, change: CatalogPatch): Promise<void> {
    const next = { ...product, ...change };
    // A product moved to another kind leaves the groups of the old one.
    if ('kindId' in change && change.kindId !== product.kindId) {
      const allowed = new Set(this.groupsOf(next.kindId).map((g) => g.id));
      next.groupIds = next.groupIds.filter((id) => allowed.has(id));
    }
    const stored = {
      kindId: next.kindId,
      groupIds: next.groupIds,
      fulfilment: next.fulfilment,
    } satisfies CatalogPatch;
    this.saving.set(product.id);
    try {
      await lastValueFrom(this.api.updateCatalogProduct(product.id, { id: product.id, ...stored }));
      this.edits.update((edits) => new Map(edits).set(product.id, stored));
      this.countsTick.update((tick) => tick + 1);
    } catch {
      // The interceptor said why; read the page again so the row shows what is stored.
      this.table.retry();
    } finally {
      this.saving.set(null);
    }
  }

  // ── many at once ─────────────────────────────────────────────────────────

  protected readonly selectedCount = computed(() => this.table.selectedIds().size);
  protected readonly bulkKind = signal<number | null>(null);
  protected readonly bulkGroups = signal<number[]>([]);
  protected readonly bulkFulfilment = signal<CatalogFulfilment | null>(null);
  protected readonly applying = signal(false);

  protected isSelected(id: number): boolean {
    return this.table.selectedIds().has(id);
  }

  protected toggle(product: CatalogProductDto, on: boolean): void {
    const original = this.table.visibleItems().find((item) => item.id === product.id) ?? product;
    const others = this.table.pageSelection().filter((item) => item.id !== product.id);
    this.table.setSelection(on ? [...others, original] : others);
  }

  protected readonly pageFullySelected = computed(
    () => this.rows().length > 0 && this.table.pageSelection().length === this.rows().length,
  );
  protected readonly pagePartlySelected = computed(
    () => this.table.pageSelection().length > 0 && !this.pageFullySelected(),
  );

  protected togglePage(on: boolean): void {
    this.table.setSelection(on ? this.table.visibleItems() : []);
  }

  protected readonly canApply = computed(
    () =>
      this.selectedCount() > 0 &&
      (this.bulkKind() !== null || this.bulkGroups().length > 0 || this.bulkFulfilment() !== null),
  );

  protected clearSelection(): void {
    this.table.clearSelection();
    this.bulkKind.set(null);
    this.bulkGroups.set([]);
    this.bulkFulfilment.set(null);
  }

  protected async apply(): Promise<void> {
    const count = this.selectedCount();
    const picked = [...this.table.selectedIds()];
    // A refusal: the interceptor said why.
    await runBusy(
      this.applying,
      () =>
        lastValueFrom(
          this.api.classifyCatalogProducts({
            productIds: picked.map(Number),
            kindId: this.bulkKind(),
            addGroupIds: this.bulkGroups(),
            fulfilment: this.bulkFulfilment(),
          }),
        ),
      () => {
        this.toast.success(this.t('orderTracking.catalog.classified', { count }));
        this.clearSelection();
      },
    );
    // Either way, the rows the bulk rewrote were read before it: a table reads its page again, the cards start
    // over, and an edit drawn over one of them would hide what was just stored.
    this.edits.update((edits) => {
      const next = new Map(edits);
      for (const id of picked) next.delete(Number(id));
      return next;
    });
    this.table.refresh();
    this.countsTick.update((tick) => tick + 1);
  }

  // ── table or cards ───────────────────────────────────────────────────────

  /** `null` until the tab has been measured: nothing is drawn for that one frame rather than the wrong shape. */
  protected readonly wide = signal<boolean | null>(null);

  constructor() {
    this.table
      .withPageSize(PAGE_SIZE)
      .withSelection()
      // The cards scroll and the table pages: whichever is drawn decides, as the screen's own width does.
      .withInfiniteScroll(() => this.wide() === false)
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set(CatalogTab.noFilters()),
        params: (f, page): GetOrderCatalogParams => ({
          ...page,
          SearchTerm: f.search,
          KindId: f.kindId,
          // Only what the tenant still sells is ever "missing": a retired product needs no filing.
          ActiveOnly: f.view === 'missing' ? true : undefined,
          UnclassifiedOnly: f.view === 'missing' ? true : undefined,
        }),
        // Suppressed: the tab draws its own failure, with a retry.
        fetch: (params) => this.api.getOrderCatalog(params, suppressErrors()),
      });

    afterNextRender(() => {
      const observer = new ResizeObserver(([entry]) =>
        this.wide.set(entry.contentRect.width >= TABLE_MIN_WIDTH),
      );
      observer.observe(this.host.nativeElement);
      this.destroyRef.onDestroy(() => observer.disconnect());
    });
  }
}
