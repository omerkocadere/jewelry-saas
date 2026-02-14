import { Karat, ProductState } from '@core/api/api-client';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';

// Karat purity options for jewelry products
export const KARAT_OPTIONS = [
  { label: '8K (333)', value: 'Karat8', multiplier: 0.333 },
  { label: '10K (417)', value: 'Karat10', multiplier: 0.417 },
  { label: '14K (585)', value: 'Karat14', multiplier: 0.585 },
  { label: '18K (750)', value: 'Karat18', multiplier: 0.75 },
  { label: '22K (916)', value: 'Karat22', multiplier: 0.916 },
  { label: '24K (999)', value: 'Karat24', multiplier: 0.999 },
] as const satisfies readonly {
  label: string;
  value: Karat;
  multiplier: number;
}[];

/**
 * Gets the minimum cost (milyem) for a given karat value.
 * @param karat - Karat type value (e.g., 'Karat14')
 * @returns Minimum cost as decimal (e.g., 0.585 for 14K)
 */
export function getKaratMultiplier(karat: Karat): number {
  const option = KARAT_OPTIONS.find((k) => k.value === karat);
  return option?.multiplier ?? 0;
}

/**
 * Validates if cost is valid for the given karat.
 * Cost must be >= karat's minimum fineness.
 * @param karat - Karat type value
 * @param cost - Cost as decimal (0.000-1.000)
 * @returns True if cost is valid
 */
export function isValidCostForKarat(karat: Karat, cost: number): boolean {
  const minCost = getKaratMultiplier(karat);
  return cost >= minCost && cost <= 1;
}

const PRODUCT_STATE_CONFIG: Record<ProductState, { label: string; severity: PrimeNGTagSeverity }> =
  {
    Draft: { label: 'Taslak', severity: 'info' },
    Active: { label: 'Aktif', severity: 'success' },
    Archived: { label: 'Arşivlendi', severity: 'warn' },
    // Eğer API'den 'Deleted' gibi extra bir state gelirse buraya eklenir.
    Deleted: { label: 'Silindi', severity: 'danger' },
  };

const UNKNOWN_STATE_CONFIG = { label: 'Bilinmiyor', severity: 'info' as PrimeNGTagSeverity };

export function getProductStateLabel(state: ProductState): string {
  return PRODUCT_STATE_CONFIG[state]?.label ?? UNKNOWN_STATE_CONFIG.label;
}

export function getProductStateSeverity(state: ProductState): PrimeNGTagSeverity {
  return PRODUCT_STATE_CONFIG[state]?.severity ?? UNKNOWN_STATE_CONFIG.severity;
}

export const PRODUCT_STATE_OPTIONS: { label: string; value: ProductState }[] = Object.entries(
  PRODUCT_STATE_CONFIG,
)
  // We do not show the 'Deleted' state in the filter dropdown; deleted products are managed in a separate trash view.
  .filter(([key]) => key !== 'Deleted')
  .map(([key, value]) => ({
    label: value.label,
    value: key as ProductState,
  }));

/**
 * Generates a product code with format: {CategoryCode}-{RandomNumber}
 * Example: PRD-48392
 */
export function generateProductCode(categoryCode = 'PRD'): string {
  const random = Math.floor(Math.random() * 90000) + 10000;
  return `${categoryCode}-${random}`;
}

/**
 * Calculates product price based on cost, weight, gold price, and profit margin.
 * Formula: Price = Cost * WeightInGrams * GoldPrice * (1 + ProfitMargin/100)
 * @param cost - Product cost as milyem (0.000-1.000)
 * @param weightInGrams - Weight in grams
 * @param goldPrice - Current gold price (TRY per gram)
 * @param profitMargin - Profit margin percentage (0-100)
 * @returns Calculated price
 */
export function calculateProductPrice(
  cost: number,
  weightInGrams: number,
  goldPrice: number,
  profitMargin: number,
): number {
  if (cost <= 0 || weightInGrams <= 0 || goldPrice <= 0 || profitMargin < 0) return 0;
  const price = cost * weightInGrams * goldPrice * (1 + profitMargin / 100);
  return Number.parseFloat(price.toFixed(2));
}
