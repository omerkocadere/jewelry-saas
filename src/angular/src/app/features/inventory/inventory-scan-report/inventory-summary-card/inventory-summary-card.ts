import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { Karat, MetalType, InventoryScanProductType } from '@core/api/api-client';
import { injectT } from '@core/i18n';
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
}

export interface PurityBreakdownEntry {
  metalType: MetalType;
  purity: Karat;
  count: number;
  grossWeight: number;
  matchPercentage?: number;
}

interface MetalGroup {
  metalType: MetalType;
  entries: PurityBreakdownEntry[];
}

@Component({
  selector: 'app-inventory-summary-card',
  imports: [DecimalPipe],
  templateUrl: './inventory-summary-card.html',
})
export class InventorySummaryCard {
  protected readonly t = injectT();

  data = input.required<InventorySummaryCardData>();

  readonly colors = computed(() => TAILWIND_COLORS[this.data().iconColor]);

  readonly isMatchCard = computed(() => this.data().matchPercentage !== undefined);

  readonly separatorClass = computed(() => {
    const cardClass = this.colors().card;
    const match = /border-\S+/.exec(cardClass);
    return match ? `border-t ${match[0]}` : 'border-t border-surface-200';
  });

  readonly metalGroups = computed<MetalGroup[]>(() => {
    const isMatch = this.isMatchCard();
    const visible = this.data().breakdowns.filter((e) =>
      isMatch ? e.matchPercentage != null : e.count > 0,
    );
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
}
