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

  logResponse: (
    id: string,
    duration: number,
    res?: HttpResponse<unknown>,
    err?: HttpErrorResponse,
  ) => {
    const icon = err ? '❌ Err' : '✅ Res';
    const status = err ? err.status : res?.status;
    const data = err ? err.error || err.message : res?.body;

    console.groupCollapsed(`${icon} [${id}] ${status} (${duration}ms)`);
    if (err) {
      console.error(data);
    } else {
      console.log(data);
    }
    console.groupEnd();
  },
};

export const generateRequestId = () => Math.random().toString(36).substring(2, 8).toUpperCase();
