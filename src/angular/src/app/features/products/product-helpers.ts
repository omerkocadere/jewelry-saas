import { ProductState } from '@core/api/api-client';
import { PrimeNGTagSeverity } from '@core/types/primeng.types';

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
  PRODUCT_STATE_CONFIG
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
 * Calculates selling weight from base weight and profit margin.
 * Formula: SellingWeight = Weight + (Weight * Margin / 100)
 * @param weightInGrams - Base weight in grams
 * @param profitMargin - Profit margin percentage (0-100)
 * @returns Calculated selling weight rounded to 3 decimals
 */
export function calculateSellingWeight(weightInGrams: number, profitMargin: number): number {
  if (weightInGrams <= 0 || profitMargin < 0) return 0;
  const sellingWeight = weightInGrams + (weightInGrams * profitMargin) / 100;
  return Number.parseFloat(sellingWeight.toFixed(3));
}

/**
 * Calculates profit margin from weight and selling weight.
 * Formula: Margin = ((SellingWeight - Weight) / Weight) * 100
 * @param weightInGrams - Base weight in grams
 * @param sellingWeight - Selling weight in grams
 * @returns Calculated profit margin percentage rounded to 2 decimals
 */
export function calculateProfitMargin(weightInGrams: number, sellingWeight: number): number {
  if (weightInGrams <= 0 || sellingWeight <= 0) return 0;
  const margin = ((sellingWeight - weightInGrams) / weightInGrams) * 100;
  return Number.parseFloat(margin.toFixed(2));
}
