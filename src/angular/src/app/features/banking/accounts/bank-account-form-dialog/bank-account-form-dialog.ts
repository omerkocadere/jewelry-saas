import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import type { BankAccountDto, SaveBankAccountCommand, SettlementUnit } from '@core/api/models';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { SETTLEMENT_UNITS_VALUED_IN_HAS } from '@shared/money';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { ToggleSwitch } from 'primeng/toggleswitch';

/**
 * Adds or edits one of the tenant's bank accounts — what a havale tender lands in.
 *
 * <p>One dialog for both, because the server is one command: two would be two places for the
 * name-uniqueness rule to drift out of step with `SaveBankAccountCommandHandler`.</p>
 */
@Component({
  selector: 'app-bank-account-form-dialog',
  imports: [AppDialog, FloatLabel, InputText, Select, ToggleSwitch, SIGNAL_FORM],
  templateUrl: './bank-account-form-dialog.html',
})
export class BankAccountFormDialog {
  private readonly api = inject(BankAccountsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The row being edited, or `null` to create one. */
  readonly account = input<BankAccountDto | null>(null);
  readonly saved = output<void>();

  protected readonly isEditMode = computed(() => this.account() !== null);
  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('bankAccount.editTitle') : this.t('bankAccount.createTitle'),
  );

  protected readonly currencyOptions = computed(() =>
    SETTLEMENT_UNITS_VALUED_IN_HAS.map((value) => ({
      value,
      label: this.t(`settlementUnit.${value}`),
    })),
  );

  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      name: this.account()?.name ?? '',
      iban: this.account()?.iban ?? '',
      // A new account is almost always the tenant's own lira account.
      currency: this.account()?.currency ?? ('TRY' as SettlementUnit),
      isActive: this.account()?.isActive ?? true,
    }),
  });

  protected readonly accountForm = form(
    this.draft,
    (path) => {
      // Mirrors SaveBankAccountCommandValidator: NotEmpty + MaximumLength(100) on the name, and 34
      // on the IBAN — the longest anywhere, and Turkey's own once spaces are stripped.
      requiredWhenTouched(path.name);
      maxLength(path.name, 100);
      maxLength(path.iban, 34);
    },
    {
      submission: {
        action: async (field) => {
          const { name, iban, currency, isActive } = this.draft();
          const existing = this.account();

          const payload = {
            id: existing?.id ?? null,
            name,
            // An emptied field clears the column rather than storing "". The server strips the
            // spaces and upper-cases it, so this sends what was typed.
            iban: iban.trim() || null,
            // An account's currency is decided when it is opened and the server refuses one on an
            // edit — it used to accept the field and never read it, so a changed currency produced a
            // green toast and a dialog that reopened showing the old value.
            currency: existing ? null : currency,
            isActive,
          } satisfies SaveBankAccountCommand;

          const failure = await submitToApi(field, (o) =>
            existing
              ? this.api.updateBankAccount(existing.id, payload, o)
              : this.api.saveBankAccount(payload, o),
          );
          if (failure) return failure;

          this.toast.success(this.t(existing ? 'bankAccount.updated' : 'bankAccount.created'));
          this.visible.set(false);
          this.saved.emit();

          return undefined;
        },
      },
    },
  );
}
