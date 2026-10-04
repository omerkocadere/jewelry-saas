import type { DestroyRef } from '@angular/core';

/**
 * `answer`, handed on for as long as the screen that asked for it is still there — and never once
 * it has gone.
 *
 * <p>For an async path that acts on what a server says. The till's is a scan: it waits for the
 * lock it is priced on, then for the piece, and goes on to judge that piece against the basket.
 * A seller who leaves the till in between takes the basket with them. Resumed, the scan found the
 * basket's lock released, opened another from a screen that was gone, read the piece again on it,
 * and could toast a refusal over whatever screen was open by then.</p>
 *
 * <p><b>It never settles once the screen is gone — neither with the answer nor with its
 * failure.</b> The path that was waiting is simply never resumed: no `then`, no `catch`, so no
 * lock is opened, no request sent, no toast shown and nothing written. The same end a wait on
 * `whenFalse` comes to, for the same reason — there is no basket left on screen to act on, and
 * nobody to read whatever would have been said.</p>
 *
 * <p><b>Asked as the answer is read, not as it lands.</b> A request that came back while the till
 * was there, and whose turn to go on comes after it was left, is dropped too: what counts is
 * whether there is a screen by the time something would be done to it.</p>
 *
 * <p>`screen` is the component's own `DestroyRef`. A write that must land whatever happens to the
 * screen — a fiş on its way — is never awaited through this.</p>
 */
export function whileOnScreen<T>(answer: Promise<T>, screen: DestroyRef): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    answer.then(
      (value) => {
        if (!screen.destroyed) resolve(value);
      },
      (error: unknown) => {
        if (!screen.destroyed) reject(error);
      },
    );
  });
}
