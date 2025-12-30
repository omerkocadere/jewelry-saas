import { Component, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { TableModule } from 'primeng/table';
import { ButtonModule } from 'primeng/button';
import { TooltipModule } from 'primeng/tooltip';
import { TagModule } from 'primeng/tag';
import { Client, CategoryDto, UpdateTenantCategorySettingCommand } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { ConfirmationHelper } from '@core/services/confirmation.helper';
import { MessageHelper } from '@core/services/message.helper';
import { PageHeaderComponent } from '@shared/ui';
import { CategoryMarginEditDialogComponent } from './category-margin-edit-dialog/category-margin-edit-dialog.component';
import { finalize } from 'rxjs';
import { CardModule } from 'primeng/card';
import { PrimeNGTagSeverity } from '@core/types/primeng.types';

interface CategorySettingRow {
  category: CategoryDto;
  tenantProfitMargin: number | null;
  effectiveMargin: number;
  hasOverride: boolean;
  tagSeverity: PrimeNGTagSeverity;
}

@Component({
  selector: 'app-tenant-category-settings',
  imports: [
    CommonModule,
    TableModule,
    ButtonModule,
    TooltipModule,
    TagModule,
    PageHeaderComponent,
    CategoryMarginEditDialogComponent,
    CardModule,
  ],
  templateUrl: './tenant-category-settings.html',
})
export class TenantCategorySettingsComponent {
  private readonly api = inject(Client);
  private readonly lookup = inject(LookupDataService);
  private readonly messageHelper = inject(MessageHelper);
  private readonly confirmationHelper = inject(ConfirmationHelper);

  loading = signal(false);
  showDialog = signal(false);
  editingCategory = signal<CategoryDto | null>(null);
  editingMargin = signal<number>(0);

  // Combined data for table display
  categoryRows = computed<CategorySettingRow[]>(() => {
    const cats = this.lookup.categories();
    const settings = this.lookup.tenantCategorySettings();

    return cats.map((category) => {
      const setting = settings.find((s) => s.categoryId === category.id);
      const tenantMargin = setting?.profitMargin ?? null;
      const effectiveMargin = tenantMargin ?? category.defaultProfitMargin;
      const hasOverride = tenantMargin !== null;

      return {
        category,
        tenantProfitMargin: tenantMargin,
        effectiveMargin,
        hasOverride,
        tagSeverity: hasOverride ? 'primary' : 'secondary', // primary (default) if override, secondary if not
      };
    });
  });

  // ============ ACTIONS ============

  reloadData() {
    this.loading.set(true);
    this.lookup
      .loadTenantCategorySettings(true)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe();
  }

  openEditDialog(row: CategorySettingRow) {
    this.editingCategory.set(row.category);
    this.editingMargin.set(row.effectiveMargin);
    this.showDialog.set(true);
  }

  onDialogSave(newMargin: number) {
    const category = this.editingCategory();
    if (!category) return;

    this.loading.set(true);

    const command: UpdateTenantCategorySettingCommand = {
      categoryId: category.id,
      profitMargin: newMargin,
    };

    this.api
      .updateTenantCategorySetting(command)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(
            `${category.name} kategorisi için kar marjı güncellendi.`,
            'Başarılı'
          );
          this.showDialog.set(false);
          this.reloadData();
        },
      });
  }

  removeOverride(row: CategorySettingRow) {
    this.confirmationHelper.confirmRemove(
      () => this.api.removeTenantCategorySetting(row.category.id),
      {
        message: `${row.category.name} kategorisi için özel kar marjı kaldırılacak ve varsayılan değer (${row.category.defaultProfitMargin}%) kullanılacak. Onaylıyor musunuz?`,
        header: 'Varsayılan Değere Dön',
        onSuccess: () => this.reloadData(),
      }
    );
  }
}
