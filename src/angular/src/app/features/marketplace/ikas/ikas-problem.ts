import { HttpErrorResponse } from '@angular/common/http';
import type { ApiProblem } from '@core/interceptors/error/http-utils';

/**
 * The RFC 9457 body of a failed ikas call, or null when there is none — a network drop, a timeout.
 *
 * <p>The screen reads it itself because these calls pass `suppressErrors()`: the page draws the
 * failure in place, so the code decides <i>which</i> panel, and the server's localized sentence is
 * what goes in it.</p>
 */
export function ikasProblem(error: unknown): ApiProblem | null {
  return error instanceof HttpErrorResponse && error.error && typeof error.error === 'object'
    ? (error.error as ApiProblem)
    : null;
}

/**
 * What to tell the reader: a refused field's message first — a date range too long is a 400 whose
 * `detail` only says "validation failed" — then the server's sentence, then the caller's fallback.
 */
export function ikasProblemMessage(error: unknown, fallback: string): string {
  const problem = ikasProblem(error);
  const fieldMessage = Object.values(problem?.errors ?? {})[0]?.[0];

  return fieldMessage ?? problem?.detail ?? fallback;
}

/** The ikas store refused the stored credentials, or this server cannot read them: connect again. */
export const RECONNECT_CODES: ReadonlySet<string> = new Set([
  'Marketplace.Ikas.CredentialsRejected',
  'Marketplace.Ikas.CredentialsUnreadable',
]);
