import type { Location } from '@angular/common';

/**
 * Whether this page load has an earlier screen of the app to step back to — the question a back arrow
 * or a close button asks before it calls `location.back()`.
 *
 * <p>The router stamps every entry it creates with a `navigationId` that counts from 1 on each page
 * load, so an id above 1 means the user has moved inside the app. `history.length` cannot say that:
 * it counts entries from before the app too — a new tab's blank page, the site a link was followed
 * from — and stepping back onto one of those leaves the app. A reload starts the count over, which
 * lands on the caller's own fallback: the safe side of the same question.</p>
 *
 * <p>Takes the `Location` rather than injecting one, so it can be asked from a click handler, long
 * after the injection context is gone.</p>
 */
export function hasEarlierScreen(location: Location): boolean {
  const state = location.getState() as { navigationId?: number } | null;

  return (state?.navigationId ?? 0) > 1;
}
