import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, ElementRef, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { GetVaultsParams, VaultDto } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { VaultFormDialog } from '../vault-form-dialog/vault-form-dialog';

interface VaultFilters {
  storeId: number | null;
  isActive: boolean | null;
  searchTerm: string;
}

const defaults = (): VaultFilters => ({ storeId: null, isActive: null, searchTerm: '' });

/**
 * Every drawer in the tenant — where they are opened, closed and staffed.
 *
 * Deliberately not narrowed to the admin's own assignments: this is the screen where assignments are
 * made, and one that hid unassigned drawers would hide exactly the ones needing attention. The
 * endpoint's `TenantAdmin` policy is what keeps sellers off it.
 */
@Component({
  selector: 'app-vault-list',
  imports: [
    NgTemplateOutlet,
    TableModule,
    ButtonDirective,
    InputText,
    Select,
    Tag,
    EmptyState,
    LoadError,
    PageHeader,
    FilterPanel,
    TableStateDirective,
    InfiniteScroll,
    InfiniteScrollFooter,
    VaultFormDialog,
    SIGNAL_FORM,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './vault-list.html',
  host: { class: 'block' },
})
export class VaultList {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(VaultsService);
  private readonly lookup = inject(LookupData);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<VaultDto>);
  protected readonly t = injectT();

  private readonly filters = signal<VaultFilters>(defaults());
  protected readonly filterForm = form(this.filters);

  protected readonly storeOptions = computed(() => [
    { value: null, label: this.t('vault.allStores') },
    ...this.lookup.stores().map((s) => ({ value: s.id, label: s.name })),
  ]);

  protected readonly statusOptions = computed(() => [
    { value: null, label: this.t('vault.allStatuses') },
    { value: true, label: this.t('vault.active') },
    { value: false, label: this.t('vault.closed') },
  ]);

  constructor() {
    this.table
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.filters,
        clear: () => this.filters.set(defaults()),
        params: (f, page): GetVaultsParams => ({
          ...page,
          StoreId: f.storeId ?? undefined,
          IsActive: f.isActive ?? undefined,
          SearchTerm: f.searchTerm,
        }),
        // Suppressed because the template renders the failure inline — otherwise one failed page
        // reaches the user twice.
        fetch: (params) => this.api.getVaults(params, suppressErrors()),
      });
  }

  protected readonly rows = this.table.visibleItems;

  protected readonly isEmpty = this.table.isEmpty;

  /**
   * Whether the emptiness is the filter's doing.
   *
   * It decides which way out the empty state offers: a tenant with no drawers needs to make one, a
   * search that matched nothing needs clearing. Offering "Yeni Kasa" to someone who has simply typed
   * a name that does not exist creates a second drawer to fix a typo.
   */
  protected readonly isFiltered = computed(() => this.table.activeFilterCount() > 0);

  // ── Create / edit ────────────────────────────────────────────────
  protected readonly dialogVisible = signal(false);
  protected readonly editing = signal<VaultDto | null>(null);

  protected openCreate(): void {
    this.editing.set(null);
    this.dialogVisible.set(true);
  }

  protected openEdit(vault: VaultDto): void {
    this.editing.set(vault);
    this.dialogVisible.set(true);
  }

  protected onSaved(): void {
    this.table.reload();
  }
}
