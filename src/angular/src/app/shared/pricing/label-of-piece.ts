/**
 * A barcoded piece's label, from the price the server answered for it on a rate lock — or null when
 * that answer is not a price.
 *
 * <p>The server prices a piece at 0 when the rate its pricing mode needs is not on the lock
 * (`ProductEnrichment.CalculatePrice`). That is "nothing quotes this piece", not a figure: read as
 * one it would put "Yeni fiyat ₺0,00" on the till's filled button or ₺0,00 in the quick sale's box, and
 * a line with no label has no floor on the server to stop it being sold there. The till and the
 * quick sale both read a piece's price on a lock, so both ask here.</p>
 */
export function labelOfPiece(price: number): number | null {
  return price > 0 ? price : null;
}
