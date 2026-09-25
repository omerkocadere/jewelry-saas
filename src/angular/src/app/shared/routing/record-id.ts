import type { CanMatchFn } from '@angular/router';

/** The largest id the backend can hand out: every entity key is a 32-bit `int`. */
const MAX_RECORD_ID = 2_147_483_647;

/** Whether a route segment can name a record: a positive whole number the server could have issued. */
export function isRecordId(value: unknown): boolean {
  return typeof value === 'string' && /^[1-9]\d*$/.test(value) && Number(value) <= MAX_RECORD_ID;
}

/**
 * A `canMatch` guard that lets a `:param` route claim only a segment that is a record id.
 *
 * <p><b>Why a route needs it.</b> A bare `path: ':id'` swallows every segment beside it, and the
 * screen behind it reads the param through `numberAttribute`, which turns "position" into `NaN`. So a
 * stale bookmark to a screen that no longer exists — `/my-vault/position`, retired with the Kasa
 * Pozisyonu — opened the drawer history instead, asked the server for `/api/Vaults/NaN` three times
 * and showed a load error with a retry that could never succeed.</p>
 *
 * <p><b>Refused, not redirected.</b> A guard returning `false` makes the router skip the route and keep
 * matching, so the URL reaches the app's own `**` like any other unknown address. The screens keep
 * their `numberAttribute` input; a number that names nothing is still the server's to answer.</p>
 *
 * <p>Reads the param from the snapshot the router builds for this match, which already carries the
 * route's own `:param`.</p>
 */
export function recordIdParam(name = 'id'): CanMatchFn {
  return (_route, _segments, { params }) => isRecordId(params[name]);
}
