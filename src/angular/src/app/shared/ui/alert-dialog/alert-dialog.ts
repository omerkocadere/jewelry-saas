import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, contentChild, input, model, TemplateRef } from '@angular/core';
import { alertAppearance, type AlertSeverity } from '@core/constants';
import { DecorativeLine } from '../decorative-line/decorative-line';
import { Dialog } from 'primeng/dialog';

/**
 * The app's two global dialogs — the message dialog and the confirm dialog — are this component.
 * Both were the same headerless centred panel twice over, down to a non-obvious accessibility fix
 * the second copy carried only a "for the same reason as above" back-reference to.
 *
 * Not to be confused with `DialogHeader`, which is the left-aligned header for *form* dialogs.
 */
@Component({
  selector: 'app-alert-dialog',
  imports: [Dialog, DecorativeLine, NgTemplateOutlet],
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

  /** An explicit icon wins over the severity's own — confirm configs can override it. */
  readonly icon = input<string>();

  /**
   * Whether the user may dismiss the dialog without answering it — the close button and Escape.
   *
   * Off for the confirm dialog, whose accepted operation may already be in flight; a dismissal there
   * would leave the user with no indication of what happened. Not about protecting `visible`, which
   * is two-way bound and safe either way.
   */
  readonly dismissable = input(true);

  protected readonly iconClass = computed(() => {
    const appearance = alertAppearance(this.severity());
    return `${this.icon() ?? appearance.icon} ${appearance.color}`;
  });
}
