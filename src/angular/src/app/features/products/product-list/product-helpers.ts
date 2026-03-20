import { Karat, ProductState } from '@core/api/api-client';
import type { TranslateFn } from '@core/i18n';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';

// Karat options with fineness coefficients for jewelry products
export const KARAT_OPTIONS = [
  { label: '8K (333)', value: '8K', fineness: 0.333, numericValue: 8 },
  { label: '10K (417)', value: '10K', fineness: 0.417, numericValue: 10 },
  { label: '14K (585)', value: '14K', fineness: 0.585, numericValue: 14 },
  { label: '18K (750)', value: '18K', fineness: 0.75, numericValue: 18 },
  { label: '22K (916)', value: '22K', fineness: 0.916, numericValue: 22 },
  { label: '24K (999)', value: '24K', fineness: 0.999, numericValue: 24 },
] as const satisfies readonly {
  label: string;
  value: Karat;
  fineness: number;
  numericValue: number;
}[];

/**
 * Gets the fineness coefficient for a given karat value.
 * @param karat - Karat type value (e.g., '14K')
 * @returns Fineness coefficient as decimal (e.g., 0.585 for 14K)
 */
export function getKaratFineness(karat: Karat): number {
  const option = KARAT_OPTIONS.find((k) => k.value === karat);
  return option?.fineness ?? 0;
}

/**
 * Validates if a workmanship rate is within the allowed range.
 * @param rate - Workmanship rate (must be >= 0 and < 100)
 * @returns True if rate is valid
 */
export function isValidWorkmanshipRate(rate: number): boolean {
  return rate >= 0 && rate < 100;
}

const PRODUCT_STATE_SEVERITY: Record<ProductState, PrimeNGTagSeverity> = {
  Draft: 'info',
  Active: 'success',
  Archived: 'warn',
  Deleted: 'danger',
};

const PRODUCT_STATE_KEY: Record<ProductState, string> = {
  Draft: 'products.state.draft',
  Active: 'products.state.active',
  Archived: 'products.state.archived',
  Deleted: 'products.state.deleted',
};

export function getProductStateLabel(t: TranslateFn, state: ProductState): string {
  const key = PRODUCT_STATE_KEY[state];
  return key ? t(key) : t('products.state.unknown');
}

export function getProductStateSeverity(state: ProductState): PrimeNGTagSeverity {
  return PRODUCT_STATE_SEVERITY[state] ?? 'info';
}

export function getProductStateOptions(t: TranslateFn): { label: string; value: ProductState }[] {
  return (
    (Object.keys(PRODUCT_STATE_KEY) as ProductState[])
      // We do not show the 'Deleted' state in the filter dropdown; deleted products are managed in a separate trash view.
      .filter((key) => key !== 'Deleted')
      .map((key) => ({
        label: t(PRODUCT_STATE_KEY[key]),
        value: key,
      }))
  );
}

/**
 * Generates a product code with format: {CategoryCode}-{RandomNumber}
 * Example: PRD-48392
 */
export function generateProductCode(categoryCode = 'PRD'): string {
  const random = Math.floor(Math.random() * 90000) + 10000;
  return `${categoryCode}-${random}`;
}

/**
 * Calculates product price based on workmanship rate, purity, weight, gold price, and profit margin.
 * Formula: Cost = WorkmanshipRate + FinenessCoefficient(Purity); Price = Cost * NetWeight * GoldPrice * (1 + ProfitMargin/100)
 * @param workmanshipRate - Dimensionless workmanship rate added on top of purity fineness coefficient
 * @param purity - Karat purity (determines the fineness coefficient)
 * @param netWeight - Net weight in grams (used for price calculations)
 * @param goldPrice - Current gold price (TRY per gram)
 * @param profitMargin - Profit margin percentage (0-10000)
 * @returns Calculated price
 */
export function calculateProductPrice(
  workmanshipRate: number,
  purity: Karat,
  netWeight: number,
  goldPrice: number,
  profitMargin: number,
): number {
  if (netWeight <= 0 || goldPrice <= 0 || profitMargin < 0) return 0;
  const cost = workmanshipRate + getKaratFineness(purity);
  const price = cost * netWeight * goldPrice * (1 + profitMargin / 100);
  return Number.parseFloat(price.toFixed(2));
}
