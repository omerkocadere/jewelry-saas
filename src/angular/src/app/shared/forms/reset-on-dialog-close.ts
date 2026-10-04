import {
  DOCUMENT,
  DestroyRef,
  Directive,
  effect,
  ElementRef,
  inject,
  untracked,
} from '@angular/core';
import { FormRoot } from '@angular/forms/signals';
import { AppDialog } from '@shared/ui';

/**
 * Clears a form's `touched`/`dirty` when the dialog around it closes.
 *
 * A `linkedSignal` re-seeds the model on open, but `touched`/`dirty` live on the field nodes, which
 * outlive the dialog — so without this, cancelling an empty submit and reopening shows "required" on
 * blank inputs. A directive rather than a per-dialog method because forgetting it fails silently;
 * on every close rather than on Cancel because a save, Escape and a backdrop click all close the
 * dialog too.
 *
 * **Twice: as the dialog is told to close, and again once its panel has left.** Only the second
 * used to happen, and it is not a moment every close reaches. The panel takes its 150 ms to leave,
 * and a dialog opened again inside them never finishes leaving: PrimeNG cancels the leave and
 * `onHide` is not raised. The till does exactly that — one `<app-product-line-dialog>` serves every
 * piece, and a scan waiting behind it asks its own price in the very next pass — so "Fiyatı gir"
 * opened on an empty box already saying "zorunludur", with the touch the *previous* piece's Cancel
 * had left. The first clear does not wait for the panel; the second is for whatever touches the
 * form while the panel is still on its way out.
 */
@Directive({
  // The `app` prefix the lint rule wants would mean an attribute each form has to remember to add,
  // which is the whole thing this directive exists to remove. Matching Angular's own `formRoot` is
  // deliberate, and it cannot collide with anything: the selector is already owned by `FormRoot`.
  // eslint-disable-next-line @angular-eslint/directive-selector
  selector: 'form[formRoot]',
})
export class ResetOnDialogClose {
  constructor() {
    // `AppDialog` and not PrimeNG's `Dialog`: the form is written inside `<app-dialog>` in the
    // caller's template, so that is what its element injector walks up to. The `p-dialog` the
    // content ends up projected into is in another view and out of reach here.
    const dialog = inject(AppDialog, { optional: true });
    if (!dialog) return;

    const root = inject(FormRoot);
    const host = inject<ElementRef<HTMLFormElement>>(ElementRef).nativeElement;
    const document = inject(DOCUMENT);

    const clear = (): void => {
      // Drop focus *before* resetting. A field still focused blurs when the panel is taken away,
      // and that blur marks it touched again. Measured with this line disabled: onHide at t+0,
      // reset lands, then the field blurs at t+2.7ms and `touched` comes back.
      const focused = document.activeElement;
      if (focused instanceof HTMLElement && host.contains(focused)) {
        focused.blur();
      }

      root.fieldTree()().reset();
    };

    // As the dialog is told to close: `visible`, read rather than listened to, because a parent
    // closes a dialog through the input as often as the dialog closes itself, and only the second
    // raises `visibleChange`. Untracked, so the form's own signals never re-run this.
    effect(() => {
      if (!dialog.visible()) untracked(clear);
    });

    // And once the panel has left. `closed` is an `OutputEmitterRef`, not an EventEmitter — no
    // `pipe`, and a manual `subscribe` is not torn down for us. The dialog usually outlives this
    // directive by nothing at all, but a leak here would keep a whole form tree alive, so the
    // unsubscribe is explicit.
    const subscription = dialog.closed.subscribe(clear);

    inject(DestroyRef).onDestroy(() => subscription.unsubscribe());
  }
}
