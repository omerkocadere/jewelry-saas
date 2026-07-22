import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { BillingCycle, CreateTenantCommand, DisplayCurrency, TenantsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { getBillingCycleOptions } from '@features/admin/subscription/subscription.utils';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { CURRENCY_OPTIONS } from '@shared/constants/currency.constants';
import { DialogHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { Password } from 'primeng/password';
import { SelectModule } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { finalize } from 'rxjs';

/**
 * SuperAdmin "New Tenant" dialog — provisions tenant + settings + admin user + first store +
 * subscription (trial or paid) via the atomic POST /api/Tenants endpoint.
 * Plan options come from the parent (Tenants already loads active plans for its filter).
 */
@Component({
  selector: 'app-create-tenant-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputTextModule,
    InputNumberModule,
    FloatLabelModule,
    CheckboxModule,
    Password,
    SelectModule,
    SelectButton,
    FieldErrors,
    DialogHeader,
  ],
  templateUrl: './create-tenant-dialog.html',
})
export class CreateTenantDialog {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(TenantsClient);
  private readonly messageHelper = inject(ToastHelper);
  protected readonly t = injectT();

  visible = model.required<boolean>();
  planOptions = input.required<{ label: string; value: number }[]>();
  saved = output<void>();

  readonly loading = signal(false);

  protected readonly currencyOptions = CURRENCY_OPTIONS;
  protected readonly billingCycleOptions = computed(() => getBillingCycleOptions(this.t));

  readonly form = this.fb.group({
    tenantName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    storeName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    adminEmail: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    adminPassword: ['', [Validators.required, Validators.minLength(6)]],
    adminFirstName: ['', [Validators.maxLength(50)]],
    adminLastName: ['', [Validators.maxLength(50)]],
    preferredCurrency: ['TRY' as DisplayCurrency, [Validators.required]],
    planId: [null as number | null, [Validators.required]],
    billingCycle: ['Monthly' as BillingCycle, [Validators.required]],
    seatCount: [1, [Validators.required, Validators.min(1)]],
    isTrial: [true],
  });

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    const formValue = this.form.getRawValue();

    const command: CreateTenantCommand = {
      tenantName: formValue.tenantName,
      storeName: formValue.storeName,
      adminEmail: formValue.adminEmail,
      adminPassword: formValue.adminPassword,
      adminFirstName: formValue.adminFirstName || null,
      adminLastName: formValue.adminLastName || null,
      preferredCurrency: formValue.preferredCurrency,
      planId: formValue.planId!,
      billingCycle: formValue.billingCycle,
      seatCount: formValue.seatCount,
      isTrial: formValue.isTrial,
    };

    this.api
      .createTenant(command)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('tenantList.createSuccess'));
          this.visible.set(false);
          this.saved.emit();
        },
      });
  }

  onCancel(): void {
    this.visible.set(false);
  }

  onHide(): void {
    this.form.reset();
  }
}
