/** Display label for a product: code, optionally suffixed with its name. Shared by the create page's
 * product-mode banner and the library's link-to-product picker. */
export function productDisplayLabel(product: {
  code: string;
  productName?: string | null;
}): string {
  return product.productName ? `${product.code} — ${product.productName}` : product.code;
}
