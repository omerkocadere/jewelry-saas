import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, contentChild, input, model, TemplateRef } from '@angular/core';
import { alertAppearance, type AlertSeverity } from '@core/constants';
import { DecorativeLine } from '../decorative-line/decorative-line';
import { AppDialog } from '../dialog/dialog';

/**
 * The app's two global dialogs — the message dialog and the confirm dialog — are this component.
 * Both were the same centred panel twice over, down to a non-obvious accessibility fix the second
 * copy carried only a "for the same reason as above" back-reference to.
 *
 * It is a **layout over {@link AppDialog}**, not a second dialog. Everything about being a dialog —
 * modal, never draggable, Back, the Escape guard, what `dismissable` means — lives there and is not
 * repeated here; `headerless` is what lets this component own the panel and centre its own icon,
 * title and message where the header bar would be.
 *
 * Not to be confused with `DialogHeader`, which is the left-aligned header for *form* dialogs.
 */
@Component({
  selector: 'app-alert-dialog',
  imports: [AppDialog, DecorativeLine, NgTemplateOutlet],
  templateUrl: './alert-dialog.html',
})
export class AlertDialog {
  readonly visible = model.required<boolean>();

  /** The caller's footer, supplied as `<ng-template #alertFooter>`. Optional — the message dialog's
   *  single OK button and the confirm dialog's button pair are both just content. */
  readonly footerTemplate = contentChild<TemplateRef<unknown>>('alertFooter');

  readonly severity = input<AlertSeverity>();
  readonly header = input.required<string>();
  readonly message = input.required<string>();

  /** Forwarded to {@link AppDialog.width}. Confirm dialogs are a couple of sentences and a button
   *  pair — the global message dialog's wider default (validation lists, dev-mode stack traces)
   *  left every confirm ("Silinsin mi?") sitting in a panel far wider than its content. */
  readonly width = input('max-w-md sm:max-w-lg lg:max-w-2xl');

  /** An explicit icon wins over the severity's own — confirm configs can override it. */
  readonly icon = input<string>();

  /**
   * The accepted operation is running — forwarded to {@link AppDialog.busy}, so the X, Escape, Back
   * and the footer buttons lock together until it finishes.
   *
   * This used to be `dismissable="false"` on the confirm dialog: a permanent lock standing in for a
   * state that lasts a second or two, which left it un-closable even before the user had answered.
   */
  readonly busy = input(false);

  protected readonly iconClass = computed(() => {
    const appearance = alertAppearance(this.severity());
    return `${this.icon() ?? appearance.icon} ${appearance.color}`;
  });
}
