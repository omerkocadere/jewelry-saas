import type { Karat, MetalType, PricingMode, ProductState } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import type { SelectItemGroup } from 'primeng/api';
import { TagSeverity } from 'primeng/types/tag';

export interface KaratOption {
  label: string;
  value: Karat;
  fineness: number;
  numericValue: number;
  metalType: MetalType;
}

interface KaratDef {
  label: string;
  value: Karat;
  fineness: number;
  numericValue: number;
}

const GOLD_KARATS: readonly KaratDef[] = [
  { label: '8K (333)', value: '8K', fineness: 0.333, numericValue: 8 },
  { label: '10K (417)', value: '10K', fineness: 0.417, numericValue: 10 },
  { label: '14K (585)', value: '14K', fineness: 0.585, numericValue: 14 },
  { label: '18K (750)', value: '18K', fineness: 0.75, numericValue: 18 },
  { label: '21K (875)', value: '21K', fineness: 0.875, numericValue: 21 },
  { label: '22K (916)', value: '22K', fineness: 0.916, numericValue: 22 },
  // 995, not 999.9 — mirrors KaratFineness.Karat24Fineness. "24 ayar" on a Turkish counter is 995
  // whether the metal is scrap, a certified bar or a finished piece; 999.9 is a refinery reference.
  { label: '24K (995)', value: '24K', fineness: 0.995, numericValue: 24 },
] satisfies readonly KaratDef[];

const SILVER_KARATS: readonly KaratDef[] = [
  { label: '800', value: '800', fineness: 0.8, numericValue: 800 },
  { label: '835', value: '835', fineness: 0.835, numericValue: 835 },
  { label: '925 (Sterling)', value: '925', fineness: 0.925, numericValue: 925 },
  { label: '999 (Fine)', value: '999', fineness: 0.999, numericValue: 999 },
] satisfies readonly KaratDef[];

export const KARAT_OPTIONS: readonly KaratOption[] = [
  ...GOLD_KARATS.map((k) => ({ ...k, metalType: 'Gold' as MetalType })),
  ...SILVER_KARATS.map((k) => ({ ...k, metalType: 'Silver' as MetalType })),
];

/**
 * Gets the fineness coefficient for a given karat value.
 * @param karat - Karat type value (e.g., '14K')
 * @returns Fineness coefficient as decimal (e.g., 0.585 for 14K) — use in math/price calculations
 */
export function getKaratFineness(karat: Karat): number {
  const option = KARAT_OPTIONS.find((k) => k.value === karat);
  return option?.fineness ?? 0;
}

/**
 * Gets the fineness mark (milyem) for a given karat value.
 * @returns Integer milyem value (e.g., 585 for 14K) — use in UI display
 */
export function getKaratFinenessMark(karat: Karat): number {
  return Math.round(getKaratFineness(karat) * 1000);
}

/** Returns the display label for a purity value (e.g. '14K (585)', '925 (Sterling)'). Returns '' for None/null/undefined. */
export function getKaratLabel(purity: Karat | null | undefined): string {
  if (purity == null) return '';
  return KARAT_OPTIONS.find((k) => k.value === purity)?.label ?? purity;
}

/**
 * Numeric form of a purity value ("14" for '14K') — what `Enum.TryParse` needs (see `Karat.cs`),
 * not the JSON string form ("14K") every response body uses.
 */
export function getKaratNumericValue(purity: Karat | null | undefined): number | undefined {
  if (purity == null) return undefined;
  return KARAT_OPTIONS.find((k) => k.value === purity)?.numericValue;
}

/**
 * Converts a purity value to the wire format the backend's query binding expects — the same
 * numeric value as {@link getKaratNumericValue}, as a `Karat`-typed string so `GetProductsParams`/
 * `ExportProductsParams` stay correctly typed while actually carrying the numeric string at runtime.
 */
export function toKaratQueryValue(purity: Karat | null | undefined): Karat | undefined {
  const numericValue = getKaratNumericValue(purity);
  return numericValue === undefined ? undefined : (String(numericValue) as Karat);
}

/**
 * Validates if a workmanship value (in milyem, 0–999) is within the allowed range.
 */
export function isValidWorkmanship(rate: number): boolean {
  return rate >= 0 && rate <= 999;
}

/**
 * Derives the UI-only "cost" (milyem) shown next to the workmanship field:
 * `cost = workmanship + finenessMark(purity)`. Returns `null` when either input is missing.
 * This is the forward half of the product form's cost↔workmanship relationship.
 */
export function deriveCostFromWorkmanship(
  workmanship: number | null,
  purity: Karat | null,
): number | null {
  return workmanship !== null && purity !== null
    ? workmanship + getKaratFinenessMark(purity)
    : null;
}

/**
 * Back-derives workmanship (milyem) from a user-typed cost: `workmanship = cost − finenessMark(purity)`,
 * rounded to an integer and clamped to the valid 0–999 range (a cost at/below the fineness floor yields 0).
 * This is the reverse half of the cost↔workmanship relationship.
 */
export function deriveWorkmanshipFromCost(cost: number, purity: Karat): number {
  return Math.max(0, Math.min(999, Math.round(cost - getKaratFinenessMark(purity))));
}

/**
 * Workmanship is stored on the DTO as a decimal rate (0–0.999) but entered and displayed in the form
 * as an integer milyem (0–999). `toMilyem`/`fromMilyem` are the single home of that ×1000 scaling —
 * one for DTO→form, the other for form→DTO — so the two sides can never drift.
 */
export function toMilyem(rate: number | null | undefined): number | null {
  return rate == null ? null : Math.round(rate * 1000);
}

export function fromMilyem(milyem: number | null | undefined): number | null {
  return milyem == null ? null : milyem / 1000;
}

const PRODUCT_STATE_SEVERITY: Record<ProductState, TagSeverity> = {
  Draft: 'info',
  Active: 'success',
  Archived: 'warn',
  Sold: 'secondary',
  Deleted: 'danger',
};

const PRODUCT_STATE_KEY: Record<ProductState, string> = {
  Draft: 'products.state.draft',
  Active: 'products.state.active',
  Archived: 'products.state.archived',
  Sold: 'products.state.sold',
  Deleted: 'products.state.deleted',
};

export function getProductStateLabel(t: TranslateFn, state: ProductState): string {
  const key = PRODUCT_STATE_KEY[state];
  return key ? t(key) : t('products.state.unknown');
}

export function getProductStateSeverity(state: ProductState): TagSeverity {
  return PRODUCT_STATE_SEVERITY[state] ?? 'info';
}

// The state as a solid stamp over a product photo, where a tinted `p-tag` washes out. Whole class
// names, never `'bg-stamp-' + x`: Tailwind only generates what it finds written out in source.
const PRODUCT_STATE_STAMP: Record<ProductState, string> = {
  Draft: 'bg-stamp-secondary',
  Active: 'bg-stamp-success',
  Archived: 'bg-stamp-warn',
  Sold: 'bg-stamp-secondary',
  Deleted: 'bg-stamp-error',
};

export function getProductStateStamp(state: ProductState): string {
  return PRODUCT_STATE_STAMP[state];
}

// The two remaining product enums, as `Record`s for the same reason as the state map above: a member
// added to the generated union fails the build here instead of silently dropping out of a dropdown.
const PRICING_MODE_KEY: Record<PricingMode, string> = {
  GramBased: 'productForm.pricingModeGramBased',
  FixedCost: 'productForm.pricingModeFixedCost',
};

const METAL_TYPE_KEY: Record<MetalType, string> = {
  Gold: 'productForm.metalTypeGold',
  Silver: 'productForm.metalTypeSilver',
};

export function getPricingModeOptions(t: TranslateFn): { label: string; value: PricingMode }[] {
  return (Object.keys(PRICING_MODE_KEY) as PricingMode[]).map((value) => ({
    label: t(PRICING_MODE_KEY[value]),
    value,
  }));
}

export function getMetalTypeOptions(t: TranslateFn): { label: string; value: MetalType }[] {
  return (Object.keys(METAL_TYPE_KEY) as MetalType[]).map((value) => ({
    label: t(METAL_TYPE_KEY[value]),
    value,
  }));
}

/** Purity filter options, grouped by metal type — same two groups as `p-select [group]="true"` expects. */
export function getPurityFilterGroups(t: TranslateFn): SelectItemGroup[] {
  return [
    {
      label: t(METAL_TYPE_KEY.Gold),
      items: KARAT_OPTIONS.filter((k) => k.metalType === 'Gold'),
    },
    {
      label: t(METAL_TYPE_KEY.Silver),
      items: KARAT_OPTIONS.filter((k) => k.metalType === 'Silver'),
    },
  ];
}

export function getProductStateOptions(t: TranslateFn): { label: string; value: ProductState }[] {
  return (
    (Object.keys(PRODUCT_STATE_KEY) as ProductState[])
      // We do not show 'Deleted' in the main filter dropdown;
      // deleted products are managed in a separate trash view.
      // 'Sold' IS included so admins can filter by sold state.
      .filter((key) => key !== 'Deleted')
      .map((key) => ({
        label: t(PRODUCT_STATE_KEY[key]),
        value: key,
      }))
  );
}
