import { Component, inject, input, linkedSignal, model, output } from '@angular/core';
import { email, form, maxLength } from '@angular/forms/signals';
import type { TenantDto, UpdateTenantCommand } from '@core/api/models';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { phoneDigits } from '@shared/utils/phone';
import { FloatLabel } from 'primeng/floatlabel';
import { InputMaskDirective } from 'primeng/inputmask';
import { InputText } from 'primeng/inputtext';
import { Textarea } from 'primeng/textarea';

@Component({
  selector: 'app-tenant-form-dialog',
  imports: [AppDialog, FloatLabel, InputMaskDirective, InputText, Textarea, SIGNAL_FORM],
  templateUrl: './tenant-form-dialog.html',
})
export class TenantFormDialog {
  private readonly api = inject(TenantsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly tenant = input.required<TenantDto>();
  readonly saved = output<void>();

  /**
   * Re-seeded from `tenant()` every time the dialog opens, so edits abandoned on a previous close
   * (Cancel, X, Escape, Back) never linger — including a reopen on the same tenant.
   *
   * `linkedSignal` and not an `effect` that patches the form: Angular asks outright to *"avoid using
   * effects for propagation of state changes"*. `tenant()` is read inside `computation`, which runs
   * in a reactive context, so it is a dependency just like `source`.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const tenant = this.tenant();
      return {
        name: tenant.name,
        description: tenant.description ?? '',
        contactEmail: tenant.contactEmail ?? '',
        // The mask formats the bare digits the API returns back into "(555) 123-4567".
        contactPhone: tenant.contactPhone ?? '',
      };
    },
  });

  protected readonly tenantForm = form(
    this.draft,
    (path) => {
      // Mirrors `UpdateTenantCommandValidator` field for field.
      requiredWhenTouched(path.name);
      maxLength(path.name, 200);

      // The server pairs `EmailAddress()` with `When(not empty)`; Angular's `email` returns early on
      // an empty value, so the two agree without a condition here.
      email(path.contactEmail);
      maxLength(path.contactEmail, 255);

      // No rule on the phone: the server's ceiling is 50 characters and the `(999) 999-9999` mask
      // cannot produce more than 14, so it could never fire.

      maxLength(path.description, 1000);
    },
    {
      submission: {
        action: async (field) => {
          const { id } = this.tenant();
          const { name, description, contactEmail, contactPhone } = this.draft();

          const command: UpdateTenantCommand = {
            name,
            description: description || null,
            contactEmail: contactEmail || null,
            // The masked input hands back "(555) 123-4567"; the API stores bare digits.
            contactPhone: phoneDigits(contactPhone),
          };

          const failure = await submitToApi(field, (o) => this.api.updateTenant(id, command, o));
          if (failure) return failure;

          this.toast.success(this.t('tenantList.formUpdateSuccess'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
