import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
} from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import type {
  InvoicingSettingsDto,
  PayFlexEnvironment,
  SavePayFlexAccountCommand,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhen, requiredWhenTouched, submitToApi } from '@shared/forms';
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
  counterEArchivePrefix: string;
  onlineEArchivePrefix: string;
  eInvoicePrefix: string;
  senderAlias: string;
}

/** A prefix as PayFlex numbers by it — or nothing, for a kind of sale the shop does not make. */
const prefixOrNull = (typed: string): string | null => typed.trim().toUpperCase() || null;

/**
 * Saves the shop's PayFlex account — or replaces the one saved. The owner's alone.
 *
 * <p>The server asks PayFlex before it stores anything — the account, and that each prefix numbers what it
 * is meant to — so a typo, or an internet-sale prefix given for the counter, is refused here, on the form,
 * rather than at the first invoice. The password is sent once and never comes back.</p>
 *
 * <p><b>PayFlex keeps e-Arşiv prefixes apart for the counter and for internet sales</b>, and refuses an
 * invoice numbered from the wrong one. So there is a box for each, shown to the shop that sells that way —
 * the counter's with the counter's plan, the internet's with the online orders' — and a shop that sells
 * one way is asked for one.</p>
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
  private readonly api = inject(InvoicingService);
  private readonly session = inject(SessionStore);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model.required<boolean>();
  readonly settings = input.required<InvoicingSettingsDto>();
  /** The settings as the server now has them, with the account saved. */
  readonly saved = output<InvoicingSettingsDto>();

  /** The shop sells at the counter: its fişler are numbered from a normal-sale prefix. */
  protected readonly counter = computed(() => this.session.canUseModule('Core'));
  /** The shop takes online orders: their invoices are numbered from an internet-sale prefix. */
  protected readonly online = computed(() => this.session.canUseModule('Marketplace'));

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
        counterEArchivePrefix: account?.counterEArchivePrefix ?? '',
        onlineEArchivePrefix: account?.onlineEArchivePrefix ?? '',
        eInvoicePrefix: account?.eInvoicePrefix ?? '',
        senderAlias: account?.senderAlias ?? '',
      };
    },
  });

  /** Live is offered only where this server issues real invoices. */
  protected readonly environmentOptions = computed(() => [
    { value: 'Test', label: this.t('invoicing.payflex.env.Test'), disabled: false },
    {
      value: 'Live',
      label: this.t('invoicing.payflex.env.Live'),
      disabled: !this.settings().liveAllowed,
    },
  ]);

  protected readonly accountForm = form(
    this.draft,
    (path) => {
      // Mirrors `SavePayFlexAccountCommandValidator`, which wants one e-Arşiv prefix at least and leaves
      // which to the shop. Here the plan says which: a shop that sells one way must give that way's, and
      // one that sells both ways may leave either out — the server then says if neither was given. The
      // prefixes' shape and the characters are the server's to police.
      requiredWhenTouched(path.institutionId);
      requiredWhenTouched(path.username);
      requiredWhenTouched(path.password);
      requiredWhen(path.counterEArchivePrefix, () => this.counter() && !this.online(), 'required');
      requiredWhen(path.onlineEArchivePrefix, () => this.online() && !this.counter(), 'required');
      requiredWhenTouched(path.eInvoicePrefix);
      maxLength(path.counterEArchivePrefix, 3);
      maxLength(path.onlineEArchivePrefix, 3);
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
            counterEArchivePrefix: prefixOrNull(draft.counterEArchivePrefix),
            onlineEArchivePrefix: prefixOrNull(draft.onlineEArchivePrefix),
            eInvoicePrefix: draft.eInvoicePrefix.trim().toUpperCase(),
            senderAlias: draft.senderAlias.trim(),
          };

          const failure = await submitToApi(field, (o) =>
            this.api
              .savePayFlexAccount(command, o)
              .pipe(tap((settings) => this.saved.emit(settings))),
          );
          if (failure) return failure;

          this.toast.success(this.t('invoicing.payflex.saved'));
          this.visible.set(false);
          return undefined;
        },
      },
    },
  );
}
