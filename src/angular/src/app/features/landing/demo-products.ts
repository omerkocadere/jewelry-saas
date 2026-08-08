/** The public sample products the landing page renders as QR codes. */

const DEMO_SHORT_CODES: readonly string[] = [
  '1111',
  '1112',
  '1113',
  '1114',
  '1115',
  '1116',
  '1117',
  '1118',
  '1119',
  '1120',
];

export interface DemoProduct {
  shortCode: string;
  label: string;
}

export const DEMO_PRODUCTS: DemoProduct[] = DEMO_SHORT_CODES.map((code, index) => ({
  shortCode: code,
  label: `Ürün ${index + 1}`,
}));

/**
 * Where the landing page's demo QR codes point.
 *
 * The production host, not the Azure Web App the CI deploys to — that one is a test site, and a
 * prospect scanning a tag off the marketing page must land on real data at a URL that stays up.
 */
export const DEMO_BASE_URL = 'https://app.kuyumsmart.com.tr';
