import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { throwError, timeout } from 'rxjs';
import { REQUEST_TIMEOUT_MS } from './http-context';

/**
 * Fails a request that has gone silent, so nothing can wait on it forever.
 *
 * `AppDialog` locks every exit while an operation is in flight — the X, Escape, Back and Cancel —
 * which is only safe if "in flight" always ends. `HttpClient` has no timeout of its own: a request
 * cut off mid-flight (a phone leaving wifi in the back of the tenant) leaves a promise that never
 * settles, and the dialog would stay shut over typed data with nothing but a page reload to escape.
 *
 * `each`, not a total budget: the window resets on every emission, so an upload streaming progress
 * events keeps itself alive however long it takes, while a stalled one still fails. That is what
 * lets one rule cover product images and a plain command alike, with nothing to exempt.
 *
 * Raised as an {@link HttpErrorResponse} with status 0 rather than RxJS's own `TimeoutError`, so it
 * travels the path every other failure does — `errorInterceptor` reports it, and a caller's
 * `catch` sees the type it already handles. Status 0 is what the browser reports for a request that
 * never reached the server, which is exactly what has happened.
 */
export const timeoutInterceptor: HttpInterceptorFn = (req, next) => {
  const ms = req.context.get(REQUEST_TIMEOUT_MS);
  if (ms <= 0) return next(req);

  return next(req).pipe(
    timeout({
      each: ms,
      with: () =>
        throwError(
          () =>
            new HttpErrorResponse({
              status: 0,
              statusText: 'Timeout',
              url: req.url,
            }),
        ),
    }),
  );
};
