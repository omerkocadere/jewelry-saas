import { DestroyRef, DOCUMENT, Directive, inject, input } from '@angular/core';
import { Dialog } from 'primeng/dialog';
import { ZIndexUtils } from 'primeng/utils';

/**
 * Makes `[appEscapeGuard]` hold for Escape, for as long as the dialog stays open — where PrimeNG's
 * own `closable`/`closeOnEscape` cannot.
 *
 * PrimeNG binds its Escape listener once, from `onBeforeEnter`, reading `closeOnEscape` and
 * `closable` at that instant (`primeng-dialog.mjs:779-789`), and unbinds it only when the container
 * is destroyed (:904). The listener it binds calls `close()` without re-reading either (:833-847).
 * So a dialog that opens escapable and *becomes* locked — `busy` turning true, or `AppDialog`'s
 * `dismissable` — still dismisses on Escape mid-request, leaving the response to land on a component
 * that is already gone. The X button (`@if (closable())`) and the mask click (:583) both re-read
 * `closable()` and are fine; Escape is the one gesture that does not.
 *
 * Takes the allowed state as an explicit input rather than reading `dialog.closable()` itself,
 * because `closable` is a single PrimeNG signal and `AppDialog` gates Escape on two independent
 * things — `busy` and `dismissable` — that PrimeNG has no way to combine.
 *
 * This listens in the capture phase, ahead of PrimeNG's own document listener, and swallows Escape
 * while locked. Suppress only — it never closes anything, so the dialog keeps its single close path
 * and this directive can never be the reason one disappears.
 *
 * Internal to `AppDialog`, which is the only `<p-dialog>` in the app and applies it unconditionally
 * so no dialog can be written without it. Not exported from `@shared/ui` for the same reason: a
 * directive you have to remember is the gap it exists to close.
 */
@Directive({ selector: 'p-dialog[appEscapeGuard]' })
export class DialogEscapeGuard {
  private readonly dialog = inject(Dialog);

  /** Whether Escape may close the dialog right now — `AppDialog`'s `escapable()`. */
  readonly appEscapeGuard = input.required<boolean>();

  constructor() {
    const document = inject(DOCUMENT);
    const onKeydown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && this.locked()) event.stopPropagation();
    };

    // `addEventListener` rather than `Renderer2.listen`, which has no way to register a capture
    // listener — and capture is the whole point: PrimeNG's listener sits on this same document,
    // bubbling, so nothing else can get ahead of it.
    document.addEventListener('keydown', onKeydown, { capture: true });
    inject(DestroyRef).onDestroy(() =>
      document.removeEventListener('keydown', onKeydown, { capture: true }),
    );
  }

  private locked(): boolean {
    return this.dialog.visible() && !this.appEscapeGuard() && isTopmostOverlay(this.dialog);
  }
}

/**
 * Whether this dialog is the topmost overlay on screen — the test PrimeNG's own Escape handler makes
 * before it closes one (`Dialog.bindDocumentEscapeListener`). A select panel or a nested dialog
 * opened above it carries a higher z-index, and a key pressed then belongs to that one.
 *
 * One spelling for the two directives that answer a key on the document: this guard, and
 * `DialogSubmitShortcut` beside it.
 */
export function isTopmostOverlay(dialog: Dialog): boolean {
  const container = dialog.container();
  return !!container && ZIndexUtils.get(container) === Number(ZIndexUtils.getCurrent());
}
