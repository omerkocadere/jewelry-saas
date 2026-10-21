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
import { TableState, TableStateDirective, ToastHelper } from '@core/ui';
import { heldValue } from '@core/utils/resource-value';
import { EmptyState, Explain, ImagePreview, LoadError } from '@shared/ui';
import { forkJoin, lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Checkbox } from 'primeng/checkbox';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Paginator, type PaginatorState } from 'primeng/paginator';
import { ProgressBar } from 'primeng/progressbar';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { TableModule } from 'primeng/table';
import { FULFILMENTS, labelled } from '../../order-labels';

const PAGE_SIZE = 25;

/**
 * How wide the tab must be for the products to be a table: five columns of controls need about this much
 * room. Measured on the tab, never on the window — the open sidebar takes ~224 px of it.
 */
const TABLE_MIN_WIDTH = 1040;

type CatalogView = 'all' | 'missing';
type CatalogPatch = Partial<
  Pick<CatalogProductDto, 'kindId' | 'groupIds' | 'fulfilment' | 'aliases'>
>;

/**
 * The web shop's products, each given what the shop's sheet wrote beside it by hand on every order: its
 * kind, its groups, stock or drawing, and the names the staff call it by. Set once here, every order of
 * the product carries it.
 *
 * <p>The tab is a work list, so it says how far along the work is: "37 / 49 ürün hazır", and the products
 * still missing something are one tap away. A product is <i>ready</i> once it has a kind and stock-or-drawing
 * (the server's own definition: <code>UnclassifiedOnly</code>); the group is optional. Only products the shop
 * still sells count: a retired one never needs filing.</p>
 *
 * <p>Each choice saves as it is made, and the row stays where it is — it is not re-read, so a product that has
 * just become ready does not slide out from under the cursor when the "missing" view is on. The next read
 * (another page, another filter, a bulk apply) shows what is stored. Fourteen necklaces of one group are
 * ticked and classified at once from the bar pinned to the foot of the screen.</p>
 *
 * <p>A table where the tab is wide, cards where it is narrow, both drawn from the same cell templates.</p>
 */
@Component({
  selector: 'app-catalog-tab',
  imports: [
    ButtonDirective,
    Checkbox,
    EmptyState,
    Explain,
    FormsModule,
    IconField,
    ImagePreview,
    InputIcon,
    InputText,
    LoadError,
    Message,
    NgTemplateOutlet,
    Paginator,
    ProgressBar,
    Select,
    SelectButton,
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
    labelled(FULFILMENTS, 'fulfilment', this.t),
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

  protected variantNames(product: CatalogProductDto): string {
    return product.variants.map((variant) => variant.name).join(', ');
  }

  // ── where the work stands ────────────────────────────────────────────────

  private readonly countsTick = signal(0);

  /**
   * How many products the shop sells and how many of them are still missing something — two one-row reads,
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

  protected readonly search = signal('');
  protected readonly kindFilter = signal<number | null>(null);
  protected readonly view = signal<CatalogView>('all');

  protected readonly viewOptions = computed(() => [
    { value: 'all' as const, label: this.t('orderTracking.catalog.view.all') },
    {
      value: 'missing' as const,
      label: this.t('orderTracking.catalog.view.missing', { count: this.missingCount() }),
    },
  ]);

  private readonly criteria = computed(() => ({
    search: this.search().trim(),
    kindId: this.kindFilter(),
    missingOnly: this.view() === 'missing',
  }));

  protected readonly failed = computed(() => this.table.viewFailed());
  /** A filter is on, so an empty list may only mean "nothing matches" — and can be cleared. */
  protected readonly filtered = computed(() => this.table.activeFilterCount() > 0);

  protected showMissing(): void {
    this.view.set('missing');
  }

  // ── the rows ─────────────────────────────────────────────────────────────

  /**
   * What the shop has just changed on a row of this page, drawn over the page as it was read. It is dropped
   * whenever a page is read afresh, which then shows what the server stored.
   */
  private readonly edits = linkedSignal<
    readonly CatalogProductDto[],
    ReadonlyMap<number, CatalogPatch>
  >({ source: this.table.items, computation: () => new Map() });

  protected readonly rows = computed(() => {
    const edits = this.edits();
    return this.table.items().map((p) => (edits.has(p.id) ? { ...p, ...edits.get(p.id) } : p));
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
      aliases: next.aliases?.trim() || null,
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
    const original = this.table.items().find((item) => item.id === product.id) ?? product;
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
    this.table.setSelection(on ? this.table.items() : []);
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
    this.applying.set(true);
    try {
      await lastValueFrom(
        this.api.classifyCatalogProducts({
          productIds: [...this.table.selectedIds()].map(Number),
          kindId: this.bulkKind(),
          addGroupIds: this.bulkGroups(),
          fulfilment: this.bulkFulfilment(),
        }),
      );
      this.toast.success(this.t('orderTracking.catalog.classified', { count }));
      this.clearSelection();
    } catch {
      // The interceptor said why.
    } finally {
      this.applying.set(false);
      this.table.retry();
      this.countsTick.update((tick) => tick + 1);
    }
  }

  // ── table or cards ───────────────────────────────────────────────────────

  /** `null` until the tab has been measured: nothing is drawn for that one frame rather than the wrong shape. */
  protected readonly wide = signal<boolean | null>(null);

  protected onPage(state: PaginatorState): void {
    this.table.first.set(state.first ?? 0);
  }

  constructor() {
    this.table
      .withPageSize(PAGE_SIZE)
      .withSelection()
      .connectSource({
        criteria: this.criteria,
        clear: () => {
          this.search.set('');
          this.kindFilter.set(null);
          this.view.set('all');
        },
        params: (f, page): GetOrderCatalogParams => ({
          ...page,
          SearchTerm: f.search,
          KindId: f.kindId,
          // Only what the shop still sells is ever "missing": a retired product needs no filing.
          ActiveOnly: f.missingOnly ? true : undefined,
          UnclassifiedOnly: f.missingOnly ? true : undefined,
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
