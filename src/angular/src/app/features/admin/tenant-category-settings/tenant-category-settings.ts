import { Component, computed, inject, signal } from '@angular/core';
import type { CategoryDto, PricingMode } from '@core/api/models';
import { TenantCategorySettingsService } from '@core/api/tenant-category-settings/tenant-category-settings.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { EmptyState, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { SortableColumn, SortIcon, Table } from 'primeng/table';
import { Tag, TagSeverity } from 'primeng/tag';
import { CategoryMarginEditDialog } from './category-margin-edit-dialog/category-margin-edit-dialog';

interface CategorySettingRow {
  category: CategoryDto;
  effectiveMargin: number;
  /** Carried on the row so opening the dialog does not have to look the setting up a second time. */
  pricingMode: PricingMode;
  hasOverride: boolean;
  /** Undefined means "no tag styling" — the default (primary) look. */
  tagSeverity: TagSeverity | undefined;
}

@Component({
  selector: 'app-tenant-category-settings',
  imports: [
    Table,
    SortableColumn,
    SortIcon,
    ButtonDirective,
    Tag,
    Card,
    EmptyState,
    PageHeader,
    CategoryMarginEditDialog,
  ],
  templateUrl: './tenant-category-settings.html',
})
export class TenantCategorySettings {
  private readonly api = inject(TenantCategorySettingsService);
  private readonly lookup = inject(LookupData);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  /**
   * The row the edit dialog is open on, or null when it is closed — one signal rather than four
   * that have to be kept in step. The dialog is mounted only while this is set, so it is built
   * fresh on every open and there is nothing to reset on close.
   */
  protected readonly editingRow = signal<CategorySettingRow | null>(null);

  /** One row per category, with its tenant override folded in where there is one. */
  protected readonly categoryRows = computed<CategorySettingRow[]>(() => {
    const overrides = new Map(
      this.lookup.tenantCategorySettings().map((setting) => [setting.categoryId, setting]),
    );

    return this.lookup.categories().map((category) => {
      const override = overrides.get(category.id);

      return {
        category,
        // `?? 0` covers the missing row only — a category the tenant has never set. The margin
        // itself is non-nullable now that the DTO says so.
        effectiveMargin: override?.profitMargin ?? 0,
        pricingMode: override?.defaultPricingMode ?? 'GramBased',
        hasOverride: override !== undefined,
        // Primary (the default look) marks an override; secondary is the inherited value.
        tagSeverity: override ? undefined : 'secondary',
      };
    });
  });

  protected reloadData(): void {
    this.lookup.refresh();
  }

  protected removeOverride(row: CategorySettingRow): void {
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
