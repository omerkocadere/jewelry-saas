import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { StoreDto, StoresClient, SubscriptionsClient } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { SessionStore } from '@core/state';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { StoreFormDialog } from '../store-form-dialog/store-form-dialog';

@Component({
  selector: 'app-store-list',
  imports: [
    CommonModule,
    TableModule,
    ButtonModule,
    TagModule,
    TooltipModule,
    CardModule,
    ConfirmDialogModule,
    PageHeaderComponent,
    StoreFormDialog,
  ],
  templateUrl: './store-list.html',
})
export class StoreList {
  private readonly api = inject(StoresClient);
  readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly subscriptionsClient = inject(SubscriptionsClient);
  private readonly lookupService = inject(LookupDataService);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  // Dialog state
  readonly dialogVisible = signal(false);
  readonly selectedStore = signal<StoreDto | null>(null);

  // Use cached stores from lookup service
  readonly stores = this.lookupService.stores;
  readonly loading = this.lookupService.storesLoading;

  // Usage resource
  protected readonly usageResource = rxResource({
    stream: () => this.subscriptionsClient.getUsage(0),
  });

  readonly usage = computed(() =>
    this.usageResource.hasValue() ? this.usageResource.value() : undefined,
  );

  openCreateDialog(): void {
    this.selectedStore.set(null);
    this.dialogVisible.set(true);
  }

  openEditDialog(store: StoreDto): void {
    this.selectedStore.set(store);
    this.dialogVisible.set(true);
  }

  confirmDelete(store: StoreDto): void {
    this.confirmationHelper.confirmDelete(() => this.api.deleteStore(store.id), {
      message: this.t('storeList.confirmDelete', { name: store.name }),
      onSuccess: () => {
        this.usageResource.reload();
        this.lookupService.refresh();
      },
    });
  }

  onDialogSaved(): void {
    this.usageResource.reload();
    this.lookupService.refresh();
  }
}
