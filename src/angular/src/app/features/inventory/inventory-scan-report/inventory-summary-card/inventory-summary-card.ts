import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { Karat, MetalType, InventoryScanProductType } from '@core/api/api-client';
import { injectT, LanguageManager } from '@core/i18n';
import { GramPipe } from '@shared/pipes/gram.pipe';
import { TAILWIND_COLORS, TailwindColor } from '@shared/types';
import { KARAT_OPTIONS } from '@features/products/product-list/product-helpers';

export interface InventorySummaryCardData {
  title: string;
  icon: string;
  iconColor: TailwindColor;
  category?: InventoryScanProductType;
  count?: number;
  grossWeight?: number;
  matchPercentage?: number;
  matchFoundCount?: number;
  matchTotalCount?: number;
  breakdowns: PurityBreakdownEntry[];
  categoryBreakdowns: CategoryBreakdownEntry[];
}

export interface PurityBreakdownEntry {
  metalType: MetalType;
  purity: Karat;
  count: number;
  grossWeight: number;
  matchPercentage?: number;
}

export interface CategoryBreakdownEntry {
  categoryName: string;
  count: number;
  grossWeight: number;
  matchPercentage?: number;
}

interface MetalGroup {
  metalType: MetalType;
  entries: PurityBreakdownEntry[];
}

// A single flattened breakdown line: a metal-group header, a divider, or a data row.
// Rows carry count/weight/match% and an optional truncate flag (category names can be long).
interface BreakdownItem {
  kind: 'header' | 'divider' | 'row';
  label?: string;
  count?: number;
  grossWeight?: number;
  matchPercentage?: number;
  truncate?: boolean;
}

@Component({
  selector: 'app-inventory-summary-card',
  imports: [DecimalPipe, GramPipe],
  templateUrl: './inventory-summary-card.html',
})
export class InventorySummaryCard {
  protected readonly t = injectT();
  private readonly lang = inject(LanguageManager);

  data = input.required<InventorySummaryCardData>();

  readonly colors = computed(() => TAILWIND_COLORS[this.data().iconColor]);

  readonly isMatchCard = computed(() => this.data().matchPercentage !== undefined);

  readonly separatorClass = computed(() => `border-t ${this.colors().border}`);

  // A row is shown when it has activity — or, on the Match% card, when it carries a percentage.
  private readonly isVisible = (e: { count: number; matchPercentage?: number }): boolean =>
    this.isMatchCard() ? e.matchPercentage != null : e.count > 0;

  private readonly metalGroups = computed<MetalGroup[]>(() => {
    const visible = this.data().breakdowns.filter(this.isVisible);
    if (!visible.length) return [];

    const sorted = [...visible].sort((a, b) => {
      if (a.metalType !== b.metalType) return a.metalType === 'Gold' ? -1 : 1;
      const aNum = KARAT_OPTIONS.find((k) => k.value === a.purity)?.numericValue ?? 0;
      const bNum = KARAT_OPTIONS.find((k) => k.value === b.purity)?.numericValue ?? 0;
      return bNum - aNum;
    });

    const groups: MetalGroup[] = [];
    for (const entry of sorted) {
      const last = groups.at(-1);
      if (last?.metalType === entry.metalType) {
        last.entries.push(entry);
      } else {
        groups.push({ metalType: entry.metalType, entries: [entry] });
      }
    }
    return groups;
  });

  // Category rows visible in this card — non-zero (or, on the Match% card, those with a percentage),
  // sorted by the active UI locale so Turkish/German collation (İ/ı, ç, ş, ö, ü, ß…) is correct.
  private readonly categoryEntries = computed<CategoryBreakdownEntry[]>(() => {
    const locale = this.lang.currentLang();
    return this.data()
      .categoryBreakdowns.filter(this.isVisible)
      .sort((a, b) => a.categoryName.localeCompare(b.categoryName, locale));
  });

  // One flattened list drives a single template loop: metal-group headers (only when both metals
  // are present) and purity rows, then a divider and the category rows. Purity and category share
  // the same row shape so the four grid columns stay aligned across both.
  readonly breakdownItems = computed<BreakdownItem[]>(() => {
    const items: BreakdownItem[] = [];

    const groups = this.metalGroups();
    const showMetalHeaders = groups.length > 1;
    for (const group of groups) {
      if (showMetalHeaders) {
        items.push({
          kind: 'header',
          label:
            group.metalType === 'Gold'
              ? this.t('productForm.metalTypeGold')
              : this.t('productForm.metalTypeSilver'),
        });
      }
      for (const e of group.entries) {
        items.push({
          kind: 'row',
          label: e.purity,
          count: e.count,
          grossWeight: e.grossWeight,
          matchPercentage: e.matchPercentage,
        });
      }
    }

    const categories = this.categoryEntries();
    if (categories.length && items.length) items.push({ kind: 'divider' });
    for (const e of categories) {
      items.push({
        kind: 'row',
        label: e.categoryName,
        count: e.count,
        grossWeight: e.grossWeight,
        matchPercentage: e.matchPercentage,
        truncate: true,
      });
    }

    return items;
  });
}
