import { inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { isRecordId } from './record-id';

/**
 * Opens the record a link names in the address bar — `?detail=12` — and takes the name back out.
 *
 * <p>How a notification's tap, or another screen's link, lands on one row of a list: the list
 * opens that row as it would for a tap of its own. Two lists each carried this subscription line
 * for line.</p>
 *
 * <p><b>The parameter is an instruction, not a place.</b> It is stripped with `replaceUrl` once it
 * has been read, so reopening the same row, a refresh or a Back into the list does not open it a
 * second time.</p>
 *
 * <p>Only an id the server could have issued is acted on ({@link isRecordId}). Anything else typed
 * there names no record, so it opens nothing and is left where it is.</p>
 *
 * <p>Call from an injection context: the subscription ends with it.</p>
 */
export function openOnQueryParam(name: string, open: (id: number) => void): void {
  const route = inject(ActivatedRoute);
  const router = inject(Router);

  route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((params) => {
    const value = params.get(name);
    if (!isRecordId(value)) return;

    open(Number(value));

    void router.navigate([], {
      relativeTo: route,
      queryParams: { [name]: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  });
}
