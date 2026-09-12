import { HttpErrorResponse } from '@angular/common/http';
import type { HttpValidationProblemDetails } from '@core/api/models';

/**
 * The code the server refuses with when the shop would lose on a line and only an owner may
 * overrule it — `SaleErrors.PriceBelowCostNeedsConfirmation`.
 *
 * <p>Both selling doors answer with it: the till (`CompleteSaleDocumentCommand`) and the quick sale
 * on the product screen (`MarkAsSoldCommand`). Both take an `acceptLoss` on the resend.</p>
 */
export const BELOW_COST = 'Sale.Price.BelowCostNeedsConfirmation';

/**
 * One losing line as the server reports it, in the `losses` member of the 409 body.
 *
 * <p><b>Generated, not hand-declared.</b> `losses` is named in
 * `Api/Extensions/OpenApiExtensions.DescribeProblemExtensions`, exactly as `code` and `traceId` are,
 * so it arrives on `HttpValidationProblemDetails` through Orval like every other contract. Writing
 * the shape out here instead would be a second copy of it to keep in step — and the frontend rules
 * say so outright: when the type is wrong, fix the OpenAPI document.</p>
 */
export type BelowCostLoss = NonNullable<HttpValidationProblemDetails['losses']>[number];

/**
 * One losing line ready to draw: the server's figures, plus the name this screen calls it by.
 *
 * <p><b>An index on the wire, a name here.</b> The server knows this line as a karat and a quantity;
 * the screen knows it as "YZK-00007 · HAS karlılık testi", already on the row in front of the seller
 * and already in their language. The caller pairs the two by index — which is why the index is what
 * travels.</p>
 */
export interface BelowCostLine extends BelowCostLoss {
  readonly label: string;
}

/**
 * The losing lines this failure carries, or `null` when it is not that refusal at all.
 *
 * <p>Reads the body's <c>code</c> rather than trusting the status: a 409 is also "kasada bu kadar
 * yok" and "başka biri önce davrandı", and neither of those is a question to put a loss table in
 * front of.</p>
 *
 * <p>An empty array, never `null`, when the code matches but no figures came with it — an older
 * server, say. The question is still the only way past the refusal, so it is asked; the dialog then
 * draws its sentence and no table.</p>
 */
export function belowCostLosses(error: unknown): BelowCostLoss[] | null {
  if (!(error instanceof HttpErrorResponse)) return null;

  const problem = error.error as HttpValidationProblemDetails | null | undefined;

  if (problem?.code !== BELOW_COST) return null;

  return problem.losses ?? [];
}

/**
 * What one line costs the shop, always positive, read in the direction its side implies.
 *
 * A piece sold under its cost loses `cost − agreed`; money paid over the metal taken in loses
 * `agreed − metal`. One subtraction here rather than a signed figure on the wire, because a sign is
 * a thing to get backwards and the side already says which way round the trade went.
 */
export function lossOf(line: BelowCostLoss): number {
  return line.side === 'Item' ? line.crossed - line.agreed : line.agreed - line.crossed;
}

/** What the whole fiş costs the shop. */
export function totalLoss(lines: readonly BelowCostLoss[]): number {
  return lines.reduce((sum, line) => sum + lossOf(line), 0);
}
