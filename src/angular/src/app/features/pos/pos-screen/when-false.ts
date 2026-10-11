import { effect, type Injector, type Signal } from '@angular/core';

/**
 * A promise for the moment `condition` no longer holds — the next look, if it does not hold now.
 *
 * <p>For an async path that has to wait on a piece of screen state it does not own. The till's is
 * "a dialog is open": a scanned piece is judged only once none is, and the scan that opened a price
 * question holds the scanner's queue until that question has closed.</p>
 *
 * <p><b>The signal is read, never listened to.</b> A watcher looks at it as it is each time it may
 * have changed, so a dialog opened the line before this was asked is seen as open. Fed from a stream
 * of past values instead, the wait would be over on a reading taken before the dialog was drawn.</p>
 *
 * <p><b>It says the condition did not hold when it looked — not that it still does not.</b> Two
 * waiters are settled by the same look, and the first to go on may open a dialog of its own. Whoever
 * waits here reads the signal again before acting on it, in the same breath as the act.</p>
 *
 * <p><b>Never settles once `injector` is destroyed.</b> The watcher goes with the screen it was
 * asked on, and the path that was waiting is simply never resumed: there is no basket left on
 * screen for it to act on, and nobody to read whatever it would have said. Asked <i>after</i> that
 * it is the same: the watcher belongs to a view that is never looked at again, so it never looks,
 * and nothing is thrown or rejected. That is why there is no "does not hold now" shortcut ahead
 * of the watcher: it would settle on a screen that is gone. (A scan's own answers no longer get
 * as far as asking once the till has been left — `whileOnScreen` — and nothing here leans on
 * that.)</p>
 */
export function whenFalse(condition: Signal<boolean>, injector: Injector): Promise<void> {
  return new Promise<void>((resolve) => {
    const watcher = effect(
      () => {
        if (condition()) return;

        watcher.destroy();
        resolve();
      },
      { injector },
    );
  });
}
