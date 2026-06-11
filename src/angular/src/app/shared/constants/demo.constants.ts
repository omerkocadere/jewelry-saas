/**
 * Demo product configuration - single source of truth
 * Used by landing page (QR codes) and product detail (navigation)
 */

/** Demo product short codes */
export const DEMO_SHORT_CODES: readonly string[] = [
  '1',
  '2',
  '3',
  '4',
  '5',
  '6',
  '7',
  '8',
  '9',
  '10',
];

/** Demo product type with label */
export interface DemoProduct {
  shortCode: string;
  label: string;
}

/** Demo products with labels for display */
export const DEMO_PRODUCTS: DemoProduct[] = DEMO_SHORT_CODES.map((code, index) => ({
  shortCode: code,
  label: `Ürün ${index + 1}`,
}));

/** Base URL for demo product links (production URL for QR codes) */
export const DEMO_BASE_URL = 'https://kuyumsmart.azurewebsites.net';
