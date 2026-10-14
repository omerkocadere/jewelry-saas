import type { HttpValidationProblemDetails } from '@core/api/models';
import { apiProblem } from '@core/interceptors/error/http-utils';

export const IDENTIFICATION_REQUIRED = 'Identification.Required';
export const IDENTIFICATION_LINKED = 'Identification.LinkedQuestion';
export const IDENTIFICATION_UNUSABLE = 'Identification.VerificationUnusable';

/** What the server says about an identification it wants: the threshold, the amount, and the earlier transactions counted. */
export type IdentificationDemand = NonNullable<HttpValidationProblemDetails['identification']>;

/** What the counter must do next: take the customer's identity, or ask whether earlier transactions are linked. */
export interface IdentificationAsk {
  readonly kind: 'identify' | 'linked';
  readonly demand: IdentificationDemand;
}

/**
 * Reads an identification demand off a refused request — `null` for anything else, and for the right code with nothing
 * to draw the dialog from. An unusable verification asks for a new one, exactly as a missing one does.
 */
export function identificationAsk(error: unknown): IdentificationAsk | null {
  const problem = apiProblem(error);
  if (!problem?.identification) return null;

  if (problem.code === IDENTIFICATION_LINKED)
    return { kind: 'linked', demand: problem.identification };
  if (problem.code === IDENTIFICATION_REQUIRED || problem.code === IDENTIFICATION_UNUSABLE)
    return { kind: 'identify', demand: problem.identification };

  return null;
}
