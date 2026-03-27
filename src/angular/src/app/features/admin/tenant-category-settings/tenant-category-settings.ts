import { CommonModule } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { CategoryDto, PricingMode, TenantCategorySettingsClient } from '@core/api/api-client';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/services/confirm-dialog.helper';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { CategoryMarginEditDialog } from './category-margin-edit-dialog/category-margin-edit-dialog';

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
    CategoryMarginEditDialog,
    CardModule,
  ],
  templateUrl: './tenant-category-settings.html',
})
export class TenantCategorySettingsComponent {
  private readonly api = inject(TenantCategorySettingsClient);
  private readonly lookup = inject(LookupDataService);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  showDialog = signal(false);
  editingCategory = signal<CategoryDto | null>(null);
  editingMargin = signal<number>(0);
  editingPricingMode = signal<PricingMode>('GramBased');

  // Combined data for table display
  categoryRows = computed<CategorySettingRow[]>(() => {
    const cats = this.lookup.categories();
    const settings = this.lookup.tenantCategorySettings();

    return cats.map((category) => {
      const setting = settings.find((s) => s.categoryId === category.id);
      const effectiveMargin = setting?.profitMargin ?? 0;
      const hasOverride = setting !== undefined;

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
    const setting = this.lookup.tenantCategorySettings().find((s) => s.categoryId === row.category.id);
    this.editingPricingMode.set(setting?.defaultPricingMode ?? 'GramBased');
    this.showDialog.set(true);
  }

  onDialogSaved() {
    this.reloadData();
  }

  removeOverride(row: CategorySettingRow) {
    this.confirmationHelper.confirmRemove(
      () => this.api.removeTenantCategorySetting(row.category.id),
      {
        message: this.t('categorySettings.removeConfirmMessage', { name: row.category.name }),
        header: this.t('categorySettings.removeConfirmHeader'),
        onSuccess: () => this.reloadData(),
      },
    );
  }
}
