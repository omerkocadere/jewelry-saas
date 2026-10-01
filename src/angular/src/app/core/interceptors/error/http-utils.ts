import { HttpErrorResponse, HttpRequest, HttpResponse } from '@angular/common/http';
import type { HttpValidationProblemDetails } from '@core/api/models';

/**
 * Any API failure body, whatever the status — the generated type, unmodified.
 *
 * Every member on it is optional, which is what lets one alias cover all three cases this
 * interceptor sees without knowing which it got: a validator failure with `errors`, a domain error
 * with only `code`/`detail`, and a response carrying no body at all. `errors` earned its `?` from
 * `DescribeProblemExtensions` (`Api/Extensions/OpenApiExtensions.cs`) — most 400s never carry one.
 */
export type ApiProblem = HttpValidationProblemDetails;

/**
 * The problem body of a failed request, or null when there is none — a network drop, a timeout, a
 * blob not yet read ({@link parseErrorBody} is for those).
 *
 * <p>For a screen that claims its own failure with `suppressErrors()` and must draw it: the `code`
 * decides <i>which</i> panel, and the server's localized sentence is what goes in it.</p>
 */
export function apiProblem(error: unknown): ApiProblem | null {
  return error instanceof HttpErrorResponse && error.error && typeof error.error === 'object'
    ? (error.error as ApiProblem)
    : null;
}

/**
 * What to tell the reader about a failure the screen draws itself: a refused field's message first —
 * a 400 whose `detail` only says "validation failed" — then the server's sentence, then the caller's
 * fallback.
 */
export function problemMessage(error: unknown, fallback: string): string {
  const problem = apiProblem(error);
  const fieldMessage = Object.values(problem?.errors ?? {})[0]?.[0];

  return fieldMessage ?? problem?.detail ?? fallback;
}

/**
 * Safely parses a Blob or JSON body.
 * Returns a partial because an error response may carry no body at all.
 */
export async function parseErrorBody(error: HttpErrorResponse): Promise<ApiProblem> {
  const body = error.error;

  if (body instanceof Blob) {
    try {
      const text = await body.text();
      const parsed = JSON.parse(text);
      return typeof parsed === 'object' && parsed !== null ? parsed : {};
    } catch {
      return {};
    }
  }

  return typeof body === 'object' && body !== null ? body : {};
}

/**
 * Logging helpers for development environment
 */
export const DevLogger = {
  logRequest: (req: HttpRequest<unknown>, id: string) => {
    console.groupCollapsed(`🚀 Req [${id}] ${req.method} ${req.url}`);
    console.log('Body:', req.body);
    console.log('Params:', req.params.toString());
    console.groupEnd();
  },

  logResponse: (id: string, duration: number, res: HttpResponse<unknown>) => {
    console.groupCollapsed(`✅ Res [${id}] ${res.status} (${duration}ms)`);
    console.log(res.body);
    console.groupEnd();
  },

  /**
   * For a request that set `SUPPRESS_ERRORS` to `'all'`: the caller handles the failure itself, so
   * the response is an expected branch rather than a fault — the startup session probe's 401 ("no
   * cookie yet") is the canonical case. Still logged, because it is real traffic worth seeing, but
   * not as an error: a console full of red for the ordinary logged-out first paint trains everyone
   * to ignore the red.
   */
  logHandled: (id: string, body: ApiProblem) => {
    console.debug(`↩️ [${id}] Handled by caller:`, body);
  },

  logError: (id: string, body: ApiProblem) => {
    console.error(`❌ [${id}] Error Parsed:`, body);
  },

  logCompleted: (id: string, duration: number) => {
    console.debug(`🏁 [${id}] Completed in ${duration}ms`);
  },
};

export const generateRequestId = () => Math.random().toString(36).substring(2, 8).toUpperCase();
