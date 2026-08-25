import type { WritableSignal } from '@angular/core';

/**
 * Runs a command behind a busy flag: raise it, await, hand off on success, lower it whatever happens.
 *
 * <p>Four screens wrote this out, and the two rules that make it correct are the ones a fifth would
 * get wrong:</p>
 *
 * <p><b>The rejection is swallowed on purpose.</b> The error toast is the HTTP interceptor's job, and
 * an unhandled rejection out of a `(click)` handler reaches nothing that would show it — so catching
 * it here is what keeps a failed write from disappearing into the console.</p>
 *
 * <p><b>The flag is lowered on the failing path too.</b> Left raised, a 409 — someone reviewed the
 * transfer first, someone else closed the count — leaves the screen permanently disabled with no way
 * back but a page reload, which on a phone at the counter means starting over.</p>
 *
 * <p>Takes a `Promise`, not an `Observable`: callers wrap with `lastValueFrom` themselves, because
 * that is the part that must never become a resource. A resource aborts its in-flight load when its
 * injection context dies, so a navigation mid-save would cancel the write with the server state
 * unknown.</p>
 *
 * @param onSuccess Runs only when the call resolved — the toast, the reload, the parent's refresh.
 * @returns Whether the call succeeded, for callers that close a dialog only on the way out.
 */
export async function runBusy(
  flag: WritableSignal<boolean>,
  call: () => Promise<unknown>,
  onSuccess?: () => void,
): Promise<boolean> {
  flag.set(true);

  try {
    await call();
    onSuccess?.();
    return true;
  } catch {
    return false;
  } finally {
    flag.set(false);
  }
}
