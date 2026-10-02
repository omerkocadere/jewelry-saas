import { Component, computed, inject, input, linkedSignal, LOCALE_ID, model, output } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  InvoicingSettingsDto,
  PayFlexEnvironment,
  SavePayFlexAccountCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { tap } from 'rxjs';

interface AccountDraft {
  environment: PayFlexEnvironment;
  institutionId: number | null;
  username: string;
  password: string;
  eArchivePrefix: string;
  eInvoicePrefix: string;
  senderAlias: string;
}

/**
 * Saves the shop's PayFlex account — or replaces the one saved. The owner's alone.
 *
 * <p>The server asks PayFlex before it stores anything — the account, and that each prefix numbers what it
 * is meant to — so a typo, or an e-Arşiv prefix kept for counter sales, is refused here, on the form, rather
 * than at the first invoice. The password is sent once and never comes back.</p>
 */
@Component({
  selector: 'app-payflex-account-dialog',
  imports: [
    AppDialog,
    FloatLabel,
    InputNumber,
    InputPassword,
    InputText,
    Message,
    SelectButton,
    SIGNAL_FORM,
  ],
  templateUrl: './payflex-account-dialog.html',
})
export class PayFlexAccountDialog {
  private readonly api = inject(MarketplaceInvoicingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model.required<boolean>();
  readonly settings = input.required<InvoicingSettingsDto>();
  /** The settings as the server now has them, with the account saved. */
  readonly saved = output<InvoicingSettingsDto>();

  /** Seeded on every open from the saved account — the password never: it is typed again or not at all. */
  private readonly draft = linkedSignal<boolean, AccountDraft>({
    source: this.visible,
    computation: () => {
      const account = this.settings().payFlexAccount;
      return {
        environment: account?.environment ?? 'Test',
        institutionId: account?.institutionId ?? null,
        username: account?.username ?? '',
        password: '',
        eArchivePrefix: account?.eArchivePrefix ?? '',
        eInvoicePrefix: account?.eInvoicePrefix ?? '',
        senderAlias: account?.senderAlias ?? '',
      };
    },
  });

  /** Live is offered only where this server issues real invoices. */
  protected readonly environmentOptions = computed(() => [
    { value: 'Test', label: this.t('marketplace.invoicing.payflex.env.Test'), disabled: false },
    {
      value: 'Live',
      label: this.t('marketplace.invoicing.payflex.env.Live'),
      disabled: !this.settings().liveAllowed,
    },
  ]);

  protected readonly accountForm = form(
    this.draft,
    (path) => {
      // Mirrors `SavePayFlexAccountCommandValidator`: everything required; the prefixes' shape and the
      // characters are the server's to police.
      requiredWhenTouched(path.institutionId);
      requiredWhenTouched(path.username);
      requiredWhenTouched(path.password);
      requiredWhenTouched(path.eArchivePrefix);
      requiredWhenTouched(path.eInvoicePrefix);
      maxLength(path.eArchivePrefix, 3);
      maxLength(path.eInvoicePrefix, 3);
      requiredWhenTouched(path.senderAlias);
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const command: SavePayFlexAccountCommand = {
            environment: draft.environment,
            institutionId: draft.institutionId ?? 0,
            username: draft.username.trim(),
            password: draft.password.trim(),
            eArchivePrefix: draft.eArchivePrefix.trim().toUpperCase(),
            eInvoicePrefix: draft.eInvoicePrefix.trim().toUpperCase(),
            senderAlias: draft.senderAlias.trim(),
          };

          const failure = await submitToApi(field, (o) =>
            this.api.savePayFlexAccount(command, o).pipe(tap((settings) => this.saved.emit(settings))),
          );
          if (failure) return failure;

          this.toast.success(this.t('marketplace.invoicing.payflex.saved'));
          this.visible.set(false);
          return undefined;
        },
      },
    },
  );
}
