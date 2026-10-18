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
import type {
  PayFlexEnvironment,
  SaveTenantPayFlexAccountCommand,
  TenantInvoicingDto,
} from '@core/api/models';
import { TenantInvoicingService } from '@core/api/tenant-invoicing/tenant-invoicing.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhen, requiredWhenTouched, submitForBody } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { sellingWays } from '../selling-ways';

interface AccountDraft {
  environment: PayFlexEnvironment;
  institutionId: number | null;
  username: string;
  password: string;
  counterEArchivePrefix: string;
  onlineEArchivePrefix: string;
  eInvoicePrefix: string;
  eInvoiceSenderAlias: string;
  eArchiveSenderAlias: string;
}

/** A prefix as PayFlex numbers by it — or nothing, for a kind of sale the tenant does not make. */
const prefixOrNull = (typed: string): string | null => typed.trim().toUpperCase() || null;

/**
 * Saves a tenant's PayFlex account — or replaces the one saved. The platform admin's alone: the account is the
 * tenant's own at PayFlex, opened through Innova and handed to us.
 *
 * <p>The server asks PayFlex before it stores anything — the account, and that each prefix numbers what it
 * is meant to — so a typo, or an internet-sale prefix given for the counter, is refused here, on the form,
 * rather than at the first invoice. The password is sent once and never comes back.</p>
 *
 * <p><b>PayFlex keeps e-Arşiv prefixes apart for the counter and for internet sales</b>, and refuses an
 * invoice numbered from the wrong one. So there is a box for each way the tenant's plan sells by
 * ({@link sellingWays}), and a tenant that sells one way is asked for one.</p>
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
  private readonly api = inject(TenantInvoicingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);

  readonly visible = model.required<boolean>();
  readonly tenantId = input.required<number>();
  /** Named in the dialog's header: real credentials typed into the wrong tenant are worse than none. */
  readonly tenantName = input.required<string>();
  readonly invoicing = input.required<TenantInvoicingDto>();
  /** The tenant's invoicing as the server now has it, with the account saved. */
  readonly saved = output<TenantInvoicingDto>();

  /** The ways the tenant sells: a prefix box for each, and the one a one-way tenant has to fill. */
  protected readonly ways = computed(() => sellingWays(this.invoicing()));

  /** Seeded on every open from the saved account — the password never: it is typed again or not at all. */
  private readonly draft = linkedSignal<boolean, AccountDraft>({
    source: this.visible,
    computation: () => {
      const account = this.invoicing().payFlexAccount;
      return {
        environment: account?.environment ?? 'Test',
        institutionId: account?.institutionId ?? null,
        username: account?.username ?? '',
        password: '',
        counterEArchivePrefix: account?.counterEArchivePrefix ?? '',
        onlineEArchivePrefix: account?.onlineEArchivePrefix ?? '',
        eInvoicePrefix: account?.eInvoicePrefix ?? '',
        eInvoiceSenderAlias: account?.eInvoiceSenderAlias ?? '',
        eArchiveSenderAlias: account?.eArchiveSenderAlias ?? '',
      };
    },
  });

  /** Live is offered only where this server issues real invoices. */
  protected readonly environmentOptions = computed(() => [
    { value: 'Test', label: this.t('tenantInvoicing.payflex.env.Test'), disabled: false },
    {
      value: 'Live',
      label: this.t('tenantInvoicing.payflex.env.Live'),
      disabled: !this.invoicing().liveAllowed,
    },
  ]);

  protected readonly accountForm = form(
    this.draft,
    (path) => {
      // What `SaveTenantPayFlexAccountCommandValidator` asks, off the same reading of the plan: a tenant that
      // sells one way must give that way's e-Arşiv prefix, and one that sells both ways — or whose plan names
      // neither — may leave either out, but not both. The server refuses each under the box it names
      // (`counterEArchivePrefix` / `onlineEArchivePrefix`; "neither" is said on the counter's), and every one
      // of those boxes is drawn for the tenant it can be said to — see `sellingWays`. The prefixes' shape and
      // the characters are the server's to police.
      requiredWhenTouched(path.institutionId);
      requiredWhenTouched(path.username);
      requiredWhenTouched(path.password);
      requiredWhen(
        path.counterEArchivePrefix,
        () => this.ways().counter && !this.ways().online,
        'required',
      );
      requiredWhen(
        path.onlineEArchivePrefix,
        () => this.ways().online && !this.ways().counter,
        'required',
      );
      requiredWhenTouched(path.eInvoicePrefix);
      maxLength(path.counterEArchivePrefix, 3);
      maxLength(path.onlineEArchivePrefix, 3);
      maxLength(path.eInvoicePrefix, 3);
      requiredWhenTouched(path.eInvoiceSenderAlias);
      requiredWhenTouched(path.eArchiveSenderAlias);
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const command: SaveTenantPayFlexAccountCommand = {
            environment: draft.environment,
            institutionId: draft.institutionId ?? 0,
            username: draft.username.trim(),
            password: draft.password.trim(),
            counterEArchivePrefix: prefixOrNull(draft.counterEArchivePrefix),
            onlineEArchivePrefix: prefixOrNull(draft.onlineEArchivePrefix),
            eInvoicePrefix: draft.eInvoicePrefix.trim().toUpperCase(),
            eInvoiceSenderAlias: draft.eInvoiceSenderAlias.trim(),
            eArchiveSenderAlias: draft.eArchiveSenderAlias.trim(),
          };

          const sent = await submitForBody(field, (o) =>
            this.api.saveTenantPayFlexAccount(this.tenantId(), command, o),
          );
          if (sent.failure) return sent.failure;

          this.saved.emit(sent.body);
          this.toast.success(this.t('tenantInvoicing.payflex.saved'));
          this.visible.set(false);
          return undefined;
        },
      },
    },
  );
}
