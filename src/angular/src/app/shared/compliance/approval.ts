import { apiProblem } from '@core/interceptors/error/http-utils';

/**
 * What the server answers when a screening holds a transaction for the owner. Neutral on purpose: the
 * seller's screen says "the owner must approve", never why.
 */
export const APPROVAL_REQUIRED = 'Approval.Required';

export function isApprovalRequired(error: unknown): boolean {
  return apiProblem(error)?.code === APPROVAL_REQUIRED;
}
