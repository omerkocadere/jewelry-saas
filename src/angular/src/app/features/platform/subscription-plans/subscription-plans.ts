import { Component, computed, inject, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  CreateSubscriptionPlanCommand,
  SubscriptionPlanDto,
  SubscriptionPlansClient,
  UpdateSubscriptionPlanCommand,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { Observable, finalize } from 'rxjs';

/**
 * Bit flags from `TenantModules` enum (backend). Serialized by System.Text.Json
 * as comma-separated names (e.g. "Core, Rfid, EInvoice"). `Core` is always included
 * by the domain on save; we surface it as a read-only chip in the UI.
 */
const ALL_MODULES = ['Rfid', 'Ecommerce', 'EInvoice', 'Accounting'] as const;
type OptionalModule = (typeof ALL_MODULES)[number];

@Component({
  selector: 'app-subscription-plans',
  templateUrl: './subscription-plans.html',
  imports: [
    AppCurrencyPipe,
    ReactiveFormsModule,
    PageHeader,
    ButtonModule,
    CardModule,
    CheckboxModule,
    DialogModule,
    FloatLabelModule,
    InputNumberModule,
    InputTextModule,
    SkeletonModule,
    TableModule,
    TagModule,
    TooltipModule,
    FieldErrors,
  ],
})
export class SubscriptionPlans {
  private readonly api = inject(SubscriptionPlansClient);
  /** App locale (bootstrap-resolved to the active language) for the locale-aware price input. */
  protected readonly locale = inject(LOCALE_ID);
  private readonly fb = inject(FormBuilder);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  protected readonly optionalModules = ALL_MODULES;

  readonly plansResource = rxResource({ stream: () => this.api.getAll() });
  readonly plans = computed<SubscriptionPlanDto[]>(() => this.plansResource.value() ?? []);

  readonly dialogVisible = signal(false);
  readonly editingId = signal<number | null>(null);
  readonly submitting = signal(false);

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    pricePerSeat: [0, [Validators.required, Validators.min(1)]],
    defaultProductLimit: this.fb.control<number | null>(null),
    modules: this.fb.nonNullable.group(
      Object.fromEntries(ALL_MODULES.map((m) => [m, false])) as Record<OptionalModule, boolean>,
    ),
  });

  /**
   * Unknown module flags returned by the backend that the UI doesn't expose as
   * checkboxes. We preserve them across edits so a SuperAdmin can't accidentally
   * strip newly added modules just by saving an old plan with an outdated UI.
   */
  private readonly unknownFlags = signal<string[]>([]);

  /** Parse a comma-separated module string into an OptionalModule[] (excluding Core). */
  protected parseModules(value: string): OptionalModule[] {
    return value
      .split(',')
      .map((m) => m.trim())
      .filter((m): m is OptionalModule => (ALL_MODULES as readonly string[]).includes(m));
  }

  /** Capture flags that are neither Core nor a known optional module. */
  private extractUnknownFlags(value: string): string[] {
    const known = new Set<string>(['Core', ...ALL_MODULES]);
    return value
      .split(',')
      .map((m) => m.trim())
      .filter((m) => m.length > 0 && !known.has(m));
  }

  protected formatModules(value: string): string[] {
    return value
      .split(',')
      .map((m) => m.trim())
      .filter((m) => m.length > 0);
  }

  openCreate(): void {
    this.editingId.set(null);
    this.unknownFlags.set([]);
    this.form.reset({
      name: '',
      pricePerSeat: 0,
      defaultProductLimit: null,
      modules: Object.fromEntries(ALL_MODULES.map((m) => [m, false])) as Record<
        OptionalModule,
        boolean
      >,
    });
    this.dialogVisible.set(true);
  }

  openEdit(plan: SubscriptionPlanDto): void {
    this.editingId.set(plan.id);
    this.unknownFlags.set(this.extractUnknownFlags(plan.enabledModules));
    const enabled = new Set(this.parseModules(plan.enabledModules));
    this.form.reset({
      name: plan.name,
      pricePerSeat: plan.pricePerSeat,
      defaultProductLimit: plan.defaultProductLimit ?? null,
      modules: Object.fromEntries(ALL_MODULES.map((m) => [m, enabled.has(m)])) as Record<
        OptionalModule,
        boolean
      >,
    });
    this.dialogVisible.set(true);
  }

  closeDialog(): void {
    this.dialogVisible.set(false);
  }

  /** Build the comma-separated TenantModules string. Always include Core, preserve unknown flags. */
  private buildModulesString(): string {
    const selected = this.form.controls.modules.getRawValue();
    const flags: string[] = ['Core'];
    for (const m of ALL_MODULES) {
      if (selected[m]) flags.push(m);
    }
    flags.push(...this.unknownFlags());
    return flags.join(', ');
  }

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const raw = this.form.getRawValue();
    const enabledModules = this.buildModulesString();
    this.submitting.set(true);

    const id = this.editingId();
    const obs$: Observable<unknown> =
      id == null
        ? this.api.create({
            name: raw.name,
            enabledModules,
            pricePerSeat: raw.pricePerSeat,
            defaultProductLimit: raw.defaultProductLimit,
          } satisfies CreateSubscriptionPlanCommand)
        : this.api.update(id, {
            id,
            name: raw.name,
            enabledModules,
            pricePerSeat: raw.pricePerSeat,
            defaultProductLimit: raw.defaultProductLimit,
          } satisfies UpdateSubscriptionPlanCommand);

    obs$.pipe(finalize(() => this.submitting.set(false))).subscribe({
      next: () => {
        this.toast.success(this.t(id == null ? 'plans.createSuccess' : 'plans.updateSuccess'));
        this.dialogVisible.set(false);
        this.plansResource.reload();
      },
    });
  }

  toggleActive(plan: SubscriptionPlanDto): void {
    const target = !plan.isActive;
    this.confirm.confirmAction(() => this.api.setActive(plan.id, { isActive: target }), {
      header: this.t(target ? 'plans.activateTitle' : 'plans.deactivateTitle'),
      message: this.t(target ? 'plans.activateConfirm' : 'plans.deactivateConfirm', {
        name: plan.name,
      }),
      severity: target ? 'success' : 'warn',
      acceptLabel: this.t(target ? 'plans.activate' : 'plans.deactivate'),
      acceptIcon: target ? 'pi pi-check-circle' : 'pi pi-ban',
      acceptSeverity: target ? 'success' : 'warn',
      successMessage: this.t(target ? 'plans.activated' : 'plans.deactivated', {
        name: plan.name,
      }),
      onSuccess: () => this.plansResource.reload(),
    });
  }
}
