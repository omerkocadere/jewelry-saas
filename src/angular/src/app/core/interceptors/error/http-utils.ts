import { HttpErrorResponse, HttpRequest, HttpResponse } from '@angular/common/http';
import { ProblemDetails } from '@core/api/api-client';

/**
 * Safely parses a Blob or JSON body.
 * Returns Partial<ProblemDetails> to handle incomplete error responses.
 */
export async function parseErrorBody(error: HttpErrorResponse): Promise<Partial<ProblemDetails>> {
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
   * For a request that set `SUPPRESS_ERROR_TOAST`: the caller handles the failure itself, so the
   * response is an expected branch rather than a fault — the startup session probe's 401 ("no cookie
   * yet") is the canonical case. Still logged, because it is real traffic worth seeing, but not as
   * an error: a console full of red for the ordinary logged-out first paint trains everyone to
   * ignore the red.
   */
  logHandled: (id: string, body: Partial<ProblemDetails>) => {
    console.debug(`↩️ [${id}] Handled by caller:`, body);
  },

  logError: (id: string, body: Partial<ProblemDetails>) => {
    console.error(`❌ [${id}] Error Parsed:`, body);
  },

  logCompleted: (id: string, duration: number) => {
    console.debug(`🏁 [${id}] Completed in ${duration}ms`);
  },
};

export const generateRequestId = () => Math.random().toString(36).substring(2, 8).toUpperCase();
