import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { CategoryDto, Client } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { ConfirmationHelper } from '@core/services/confirmation.helper';
import { MessageHelper } from '@core/services/message.helper';
import { PrimeNGTagSeverity } from '@core/types/primeng.types';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { CategoryMarginEditDialogComponent } from './category-margin-edit-dialog/category-margin-edit-dialog.component';

interface CategorySettingRow {
  category: CategoryDto;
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
  private readonly confirmationHelper = inject(ConfirmationHelper);

  showDialog = signal(false);
  editingCategory = signal<CategoryDto | null>(null);
  editingMargin = signal<number>(0);

  // Combined data for table display
  categoryRows = computed<CategorySettingRow[]>(() => {
    const cats = this.lookup.categories();
    const settings = this.lookup.tenantCategorySettings();

    return cats.map((category) => {
      const setting = settings.find((s) => s.categoryId === category.id);
      const effectiveMargin = setting?.profitMargin ?? 0;
      const hasOverride = setting?.profitMargin !== undefined;

      return {
        category,
        effectiveMargin,
        hasOverride,
        tagSeverity: hasOverride ? undefined : 'secondary', // primary (default) if override, secondary if not
      };
    });
  });

  // ============ ACTIONS ============

  reloadData() {
    this.lookup.refresh();
  }

  openEditDialog(row: CategorySettingRow) {
    this.editingCategory.set(row.category);
    this.editingMargin.set(row.effectiveMargin);
    this.showDialog.set(true);
  }

  onDialogSaved() {
    this.reloadData();
  }

  removeOverride(row: CategorySettingRow) {
    this.confirmationHelper.confirmRemove(
      () => this.api.removeTenantCategorySetting(row.category.id),
      {
        message: `${row.category.name} kategorisi için özel kar marjı kaldırılacak. Onaylıyor musunuz?`,
        header: 'Varsayılan Değere Dön',
        onSuccess: () => this.reloadData(),
      }
    );
  }
}
