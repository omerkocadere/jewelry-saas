import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
} from '@angular/core';
import { email, form, maxLength, minLength } from '@angular/forms/signals';
import type { BillingCycle, CreateTenantCommand, DisplayCurrency } from '@core/api/models';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { getBillingCycleOptions } from '@features/admin/subscription/subscription.utils';
import { CURRENCY_OPTIONS } from '@shared/money';
import { SIGNAL_FORM, atLeast, newPassword, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { Checkbox } from 'primeng/checkbox';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputPassword } from 'primeng/inputpassword';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';

/**
 * SuperAdmin "New Tenant" dialog — provisions tenant + settings + admin user + first store +
 * subscription (trial or paid) via the atomic POST /api/Tenants endpoint.
 * Plan options come from the parent (Tenants already loads active plans for its filter).
 */
@Component({
  selector: 'app-create-tenant-dialog',
  imports: [
    AppDialog,
    Checkbox,
    FloatLabel,
    InputNumber,
    InputPassword,
    InputText,
    Select,
    SelectButton,
    SIGNAL_FORM,
  ],
  templateUrl: './create-tenant-dialog.html',
})
export class CreateTenantDialog {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  private readonly api = inject(TenantsService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  readonly planOptions = input.required<{ label: string; value: number }[]>();
  readonly saved = output<void>();

  protected readonly currencyOptions = CURRENCY_OPTIONS;
  protected readonly billingCycleOptions = computed(() => getBillingCycleOptions(this.t));

  /**
   * Blank again every time the dialog opens — the component stays mounted between tenants, so
   * without this the next admin to open it would find the previous provisioning still typed in.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => ({
      tenantName: '',
      storeName: '',
      adminEmail: '',
      adminPassword: '',
      adminFirstName: '',
      adminLastName: '',
      preferredCurrency: 'TRY' as DisplayCurrency,
      planId: null as number | null,
      billingCycle: 'Monthly' as BillingCycle,
      seatCount: 1 as number | null,
      isTrial: true,
    }),
  });

  protected readonly createForm = form(
    this.draft,
    (path) => {
      // Bounds mirror `CreateTenantCommandValidator`. The two-character floors on the names are the
      // UI's own — the server only says `NotEmpty()` — and are carried over from the reactive form.
      requiredWhenTouched(path.tenantName);
      minLength(path.tenantName, 2);
      maxLength(path.tenantName, 200);

      requiredWhenTouched(path.storeName);
      minLength(path.storeName, 2);
      maxLength(path.storeName, 200);

      requiredWhenTouched(path.adminEmail);
      email(path.adminEmail);
      maxLength(path.adminEmail, 256);

      // `NotEmpty().MinimumLength(6)`, which is also what `IdentityServiceExtensions` enforces.
      newPassword(path.adminPassword);

      maxLength(path.adminFirstName, 50);
      maxLength(path.adminLastName, 50);

      requiredWhenTouched(path.planId);

      requiredWhenTouched(path.seatCount);
      // `atLeast`, not `min`: `min` also hands the bound to the box, which turns a typed 0 into 1
      // as focus leaves it — a tenant provisioned with a seat count nobody typed. The box keeps
      // `[min]="0"`, which only keeps the minus sign out.
      atLeast(path.seatCount, 1);

      // No rule on the currency or the billing cycle: both are seeded, the `p-selectbutton` is
      // `[allowEmpty]="false"` and the cycle's `p-select` has no clear button, so neither can be
      // emptied and a `required` on them could never fire.
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();

          const command: CreateTenantCommand = {
            tenantName: draft.tenantName,
            storeName: draft.storeName,
            adminEmail: draft.adminEmail,
            adminPassword: draft.adminPassword,
            adminFirstName: draft.adminFirstName || null,
            adminLastName: draft.adminLastName || null,
            preferredCurrency: draft.preferredCurrency,
            // Non-null by validation — `submit()` touches the tree before it reads validity.
            planId: draft.planId!,
            billingCycle: draft.billingCycle,
            seatCount: draft.seatCount!,
            isTrial: draft.isTrial,
          };

          const failure = await submitToApi(field, (o) => this.api.createTenant(command, o));
          if (failure) return failure;

          this.toast.success(this.t('tenantList.createSuccess'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
