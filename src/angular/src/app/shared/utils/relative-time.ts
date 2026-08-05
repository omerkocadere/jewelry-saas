import { type Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { formatDistanceToNow, type Locale } from 'date-fns';
import { interval, map } from 'rxjs';

/**
 * Changes once a minute, for views that render elapsed time.
 *
 * Elapsed time is the one string whose value moves while its input stands still, so something has to
 * push it. Read this in the `computed` that builds the label — a *pure pipe* cannot do the job, since
 * Angular skips `transform` entirely while the input is identity-equal, and the ISO timestamp never
 * changes. Read it inside a `computed` rather than calling `formatRelativeTime` straight from the
 * template: the memo keeps one CD pass from producing two different answers, which is NG0100.
 *
 * Call from an injection context; `toSignal` unsubscribes on destroy.
 *
 * Counts from 1, not from `interval`'s own 0: signals compare with `Object.is`, so emitting 0 into a
 * signal seeded with 0 is not a change and the *first* minute's refresh is dropped silently.
 */
export function injectMinuteTick(): Signal<number> {
  return toSignal(
    interval(60_000).pipe(map((n) => n + 1)),
    { initialValue: 0 },
  );
}

/**
 * "3 minutes ago" / "3 dakika önce" for an ISO timestamp, in the caller's locale.
 *
 * Lives in `shared/` because two unrelated surfaces need it — the QR-scan live feed and the
 * notification bell — and a second copy is how the two would drift apart.
 *
 * Always feed this a *server* timestamp. A client-stamped `new Date()` makes the distance read
 * "less than a minute ago" for every row regardless of when the event actually happened, which is
 * exactly the bug `NotificationSseEvent.Created` was added to fix.
 *
 * A missing or unparseable value degrades to an empty string rather than throwing into a template.
 * Only *that* case is swallowed — the check is on the parsed date, not a `try`/`catch` around the
 * call. A blanket catch here would also hide a mis-mapped `Locale` or a date-fns contract change,
 * both of which blank every row in the feed with nothing in the console.
 */
export function formatRelativeTime(
  iso: string | null | undefined,
  locale: Locale | undefined,
): string {
  if (!iso) return '';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return '';
  return formatDistanceToNow(date, { locale, addSuffix: true });
}
