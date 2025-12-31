import { CommonModule } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { PageHeaderComponent } from '@shared/ui';
import { Client, TenantDto, ToggleTenantStatusCommand } from '../../../core/api/api-client';
import { ConfirmationHelper } from '../../../core/services';
import { TableState } from '../../../core/ui';
import { TenantFormDialog } from './tenant-form-dialog/tenant-form-dialog';
import { TableStateDirective } from '@core/ui/table-state.directive';

@Component({
  selector: 'app-tenants',
  imports: [
    CommonModule,
    ReactiveFormsModule,
    ButtonModule,
    TableModule,
    TagModule,
    InputTextModule,
    FloatLabelModule,
    SelectModule,
    TooltipModule,
    PageHeaderComponent,
    TenantFormDialog,
    TableStateDirective,
  ],
  providers: [TableState],
  templateUrl: './tenants.html',
})
export class Tenants implements OnInit {
  private readonly api = inject(Client);
  private readonly confirmation = inject(ConfirmationHelper);
  readonly tenantsTable = inject(TableState<TenantDto>);

  // Filter form
  filterForm = new FormGroup({
    searchTerm: new FormControl<string | null>(null),
    isActive: new FormControl<boolean | null>(null),
  });

  // Status filter options
  statusOptions = [
    { label: 'Aktif', value: true },
    { label: 'Pasif', value: false },
  ];

  // Dialog state
  dialogVisible = signal(false);
  editingTenant = signal<TenantDto | null>(null);

  ngOnInit(): void {
    this.tenantsTable.withFilter(this.filterForm).connectSource((f, args) => {
      return this.api.getAllTenants(f.isActive, ...args);
    });
  }

  openCreateDialog(): void {
    this.editingTenant.set(null);
    this.dialogVisible.set(true);
  }

  openEditDialog(tenant: TenantDto): void {
    this.editingTenant.set(tenant);
    this.dialogVisible.set(true);
  }

  onTenantSaved(): void {
    this.dialogVisible.set(false);
    this.tenantsTable.reload();
  }

  toggleTenantStatus(tenant: TenantDto): void {
    const newStatus = !tenant.isActive;
    const message = newStatus
      ? `"${tenant.name}" kiracısını aktifleştirmek istediğinizden emin misiniz?`
      : `"${tenant.name}" kiracısını pasifleştirmek istediğinizden emin misiniz?`;

    const command: ToggleTenantStatusCommand = {
      id: tenant.id,
      isActive: newStatus,
    };

    this.confirmation.confirm(() => this.api.toggleTenantStatus(tenant.id, command), {
      header: newStatus ? 'Kiracıyı Aktifleştir' : 'Kiracıyı Pasifleştir',
      message: message,
      icon: 'pi pi-exclamation-triangle',
      acceptSeverity: newStatus ? 'success' : 'danger',
      successMessage: newStatus ? 'Kiracı aktifleştirildi' : 'Kiracı pasifleştirildi',
      onSuccess: () => this.tenantsTable.reload(),
    });
  }

  deleteTenant(tenant: TenantDto): void {
    this.confirmation.confirmDelete(() => this.api.deleteTenant(tenant.id), {
      header: 'Kiracıyı Sil',
      message: `"${tenant.name}" kiracısını silmek istediğinizden emin misiniz? Bu işlem geri alınamaz ve tüm ilgili veriler (mağazalar, kullanıcılar, ürünler) silinecektir.`,
      onSuccess: () => this.tenantsTable.reload(),
    });
  }
}
