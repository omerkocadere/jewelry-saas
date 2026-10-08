import { DestroyRef, DOCUMENT, Directive, inject, input } from '@angular/core';
import { Dialog } from 'primeng/dialog';
import { ZIndexUtils } from 'primeng/utils';

/**
 * Ctrl+Enter (⌘+Enter on a Mac) confirms the dialog, as if its submit button were pressed.
 *
 * Plain Enter cannot do it: the amount box spends Enter on "add this line", a textarea on a new
 * line, and a select or a date box on opening itself — and a stray Enter must never write a movement
 * of gold. A chord nobody presses by accident has none of those collisions.
 *
 * Listens on the document, bubbling, so it fires from wherever focus is — including nowhere, which is
 * where focus lands once the amount box closes — and so a handler that already took the key
 * (`defaultPrevented`) keeps it. Only the topmost overlay answers, the same test
 * {@link DialogEscapeGuard} makes: a select panel or a nested dialog above this one owns the key.
 *
 * Internal to `AppDialog`, which applies it unconditionally; `appSubmitShortcut` is what to run, or
 * `null` while the dialog has nothing it may confirm right now (busy, disabled, no footer).
 */
@Directive({ selector: 'p-dialog[appSubmitShortcut]' })
export class DialogSubmitShortcut {
  private readonly dialog = inject(Dialog);

  readonly appSubmitShortcut = input.required<(() => void) | null>();

  constructor() {
    const document = inject(DOCUMENT);
    const onKeydown = (event: KeyboardEvent) => {
      if (event.key !== 'Enter' || !(event.ctrlKey || event.metaKey)) return;
      if (event.defaultPrevented || event.repeat || event.isComposing) return;

      const run = this.appSubmitShortcut();
      if (!run || !this.dialog.visible() || !this.isTopmost()) return;

      event.preventDefault();
      run();
    };

    document.addEventListener('keydown', onKeydown);
    inject(DestroyRef).onDestroy(() => document.removeEventListener('keydown', onKeydown));
  }

  private isTopmost(): boolean {
    const container = this.dialog.container();
    return !!container && ZIndexUtils.get(container) === Number(ZIndexUtils.getCurrent());
  }
}
