import { Component, inject, signal } from '@angular/core';
import type { StoreDto } from '@core/api/models';
import { StoresService } from '@core/api/stores/stores.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { EmptyState, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { StoreFormDialog } from '../store-form-dialog/store-form-dialog';

@Component({
  selector: 'app-store-list',
  imports: [EmptyState, TableModule, ButtonDirective, Card, PageHeader, StoreFormDialog],
  templateUrl: './store-list.html',
})
export class StoreList {
  private readonly api = inject(StoresService);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  protected readonly dialogVisible = signal(false);
  protected readonly selectedStore = signal<StoreDto | null>(null);

  // One owner for the store list — the same cached rows every other screen reads.
  protected readonly stores = this.lookup.stores;
  protected readonly loading = this.lookup.storesLoading;

  protected openCreateDialog(): void {
    this.selectedStore.set(null);
    this.dialogVisible.set(true);
  }

  protected openEditDialog(store: StoreDto): void {
    this.selectedStore.set(store);
    this.dialogVisible.set(true);
  }

  protected confirmDelete(store: StoreDto): void {
    this.confirmationHelper.confirmDelete(() => this.api.deleteStore(store.id), {
      message: this.t('storeList.confirmDelete', { name: store.name }),
      onSuccess: () => this.lookup.refreshStores(),
    });
  }

  protected onDialogSaved(): void {
    this.lookup.refreshStores();
  }
}
