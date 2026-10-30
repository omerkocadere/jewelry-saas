import { DatePipe } from '@angular/common';
import { Component, inject, input, linkedSignal, model, output } from '@angular/core';
import { form } from '@angular/forms/signals';
import { IkasConnectionService } from '@core/api/ikas-connection/ikas-connection.service';
import type { ConnectIkasCommand, IkasConnectionDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';

/**
 * Connects the tenant's ikas store, replaces its credentials, or forgets them — the owner's alone. One
 * connection per tenant, read by the online orders and the order-tracking panel alike.
 *
 * <p>The server asks ikas before it stores anything, so a typo is refused here, on the form, rather
 * than surfacing later as an empty order list. The secret is sent once and never comes back: the
 * dialog shows what it can of the stored connection — the start of the Client ID and when ikas last
 * accepted it — and nothing that would let a screen reveal the secret.</p>
 */
@Component({
  selector: 'app-ikas-connect-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    DatePipe,
    FloatLabel,
    InputPassword,
    InputText,
    SIGNAL_FORM,
  ],
  templateUrl: './ikas-connect-dialog.html',
})
export class IkasConnectDialog {
  private readonly api = inject(IkasConnectionService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The stored connection, when there is one — replacing it is the same form. */
  readonly connection = input<IkasConnectionDto | null>(null);
  /** The tenant's connection changed: `connected` for a new or replaced one, `disconnected` when forgotten. */
  readonly changed = output<'connected' | 'disconnected'>();

  /** Emptied on every open: a secret left typed in a closed dialog is a secret left on the screen. */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({ clientId: '', clientSecret: '' }),
  });

  protected readonly connectForm = form(
    this.draft,
    (path) => {
      // Mirrors `ConnectIkasCommandValidator`: both required; the lengths are the server's to police.
      requiredWhenTouched(path.clientId);
      requiredWhenTouched(path.clientSecret);
    },
    {
      submission: {
        action: async (field) => {
          const { clientId, clientSecret } = this.draft();
          const command: ConnectIkasCommand = {
            clientId: clientId.trim(),
            clientSecret: clientSecret.trim(),
          };

          const failure = await submitToApi(field, (o) => this.api.connectIkas(command, o));
          if (failure) return failure;

          this.toast.success(this.t('marketplace.ikas.connect.success'));
          this.visible.set(false);
          this.changed.emit('connected');
          return undefined;
        },
      },
    },
  );

  protected disconnect(): void {
    this.confirm.confirmAction(() => this.api.disconnectIkas(), {
      header: this.t('marketplace.ikas.disconnect.title'),
      message: this.t('marketplace.ikas.disconnect.message'),
      successMessage: this.t('marketplace.ikas.disconnect.success'),
      severity: 'error',
      acceptLabel: this.t('marketplace.ikas.disconnect.confirm'),
      acceptIcon: 'pi pi-times-circle',
      acceptSeverity: 'danger',
      onSuccess: () => {
        this.visible.set(false);
        this.changed.emit('disconnected');
      },
    });
  }
}
