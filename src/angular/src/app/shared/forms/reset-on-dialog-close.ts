import { DOCUMENT, DestroyRef, Directive, ElementRef, inject } from '@angular/core';
import { FormRoot } from '@angular/forms/signals';
import { AppDialog } from '@shared/ui';

/**
 * Clears a form's `touched`/`dirty` when the dialog around it closes.
 *
 * A `linkedSignal` re-seeds the model on open, but `touched`/`dirty` live on the field nodes, which
 * outlive the dialog — so without this, cancelling an empty submit and reopening shows "required" on
 * blank inputs. A directive rather than a per-dialog method because forgetting it fails silently;
 * `onHide` rather than Cancel because a save, Escape and a backdrop click all close the dialog too.
 *
 * @see docs/SIGNAL-FORMS-MIGRATION.md §3 — the measurements behind this, including the focus race.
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

    // `closed` is an `OutputEmitterRef`, not an EventEmitter — no `pipe`, and a manual `subscribe`
    // is not torn down for us. The dialog usually outlives this directive by nothing at all, but a
    // leak here would keep a whole form tree alive, so the unsubscribe is explicit.
    const subscription = dialog.closed.subscribe(() => {
      // Drop focus *before* resetting — see the class doc. Measured with this line disabled:
      // onHide at t+0, reset lands, then the field blurs at t+2.7ms and `touched` comes back.
      const focused = document.activeElement;
      if (focused instanceof HTMLElement && host.contains(focused)) {
        focused.blur();
      }

      root.fieldTree()().reset();
    });

    inject(DestroyRef).onDestroy(() => subscription.unsubscribe());
  }
}
