import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength, min } from '@angular/forms/signals';
import type {
  CreateSubscriptionPlanCommand,
  SubscriptionPlanDto,
  UpdateSubscriptionPlanCommand,
} from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { AppDialog, EmptyState, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Checkbox } from 'primeng/checkbox';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';

/**
 * Bit flags from `TenantModules` enum (backend). Serialized by System.Text.Json
 * as comma-separated names (e.g. "Core, Rfid, EInvoice"). `Core` is always included
 * by the domain on save; we surface it as a read-only chip in the UI.
 */
const ALL_MODULES = ['Rfid', 'Ecommerce', 'EInvoice', 'Accounting'] as const;
type OptionalModule = (typeof ALL_MODULES)[number];

interface PlanFormModel {
  name: string;
  pricePerSeat: number | null;
  defaultProductLimit: number | null;
  modules: Record<OptionalModule, boolean>;
}

const splitModules = (value: string): string[] =>
  value
    .split(',')
    .map((m) => m.trim())
    .filter((m) => m.length > 0);

/** The checkbox map for a plan's module string. `Core` is implicit and never gets a box. */
function moduleFlags(enabledModules: string): Record<OptionalModule, boolean> {
  const enabled = new Set(splitModules(enabledModules));
  return Object.fromEntries(ALL_MODULES.map((m) => [m, enabled.has(m)])) as Record<
    OptionalModule,
    boolean
  >;
}

@Component({
  selector: 'app-subscription-plans',
  templateUrl: './subscription-plans.html',
  imports: [
    AppDialog,
    AppCurrencyPipe,
    SIGNAL_FORM,
    EmptyState,
    PageHeader,
    ButtonDirective,
    Card,
    Checkbox,
    FloatLabel,
    InputNumber,
    InputText,
    Skeleton,
    TableModule,
    Tag,
    Tooltip,
  ],
})
export class SubscriptionPlans {
  private readonly api = inject(SubscriptionPlansService);
  /** App locale (bootstrap-resolved to the active language) for the locale-aware price input. */
  protected readonly locale = inject(LOCALE_ID);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  protected readonly optionalModules = ALL_MODULES;
  protected readonly formatModules = splitModules;

  protected readonly plansResource = rxResource({ stream: () => this.api.getAll() });
  // `hasValue()` guard: reading `value()` of an errored resource THROWS (ResourceValueError).
  protected readonly plansLoaded = computed(() => this.plansResource.hasValue());
  protected readonly plans = computed<SubscriptionPlanDto[]>(() =>
    this.plansResource.hasValue() ? this.plansResource.value() : [],
  );

  protected readonly dialogVisible = signal(false);
  /** The plan being edited, or `null` to create one. */
  private readonly editing = signal<SubscriptionPlanDto | null>(null);
  protected readonly isEditMode = computed(() => this.editing() !== null);

  /**
   * Module flags the backend returned that this screen has no checkbox for. Carried through an edit
   * so saving an old plan from an outdated UI cannot silently strip a module added since.
   */
  private readonly unknownFlags = computed(() => {
    const known = new Set<string>(['Core', ...ALL_MODULES]);
    return splitModules(this.editing()?.enabledModules ?? '').filter((m) => !known.has(m));
  });

  /**
   * Blank for a new plan, the selected one for an edit, and re-seeded every time the dialog opens —
   * the component stays mounted between plans, so without this the next one opened would still show
   * the previous one's values. `editing()` is read inside `computation`, which runs in a reactive
   * context, so it is a dependency just like `source`.
   */
  private readonly draft = linkedSignal({
    source: this.dialogVisible,
    computation: (): PlanFormModel => {
      const plan = this.editing();
      return {
        name: plan?.name ?? '',
        pricePerSeat: plan?.pricePerSeat ?? null,
        defaultProductLimit: plan?.defaultProductLimit ?? null,
        modules: moduleFlags(plan?.enabledModules ?? ''),
      };
    },
  });

  protected readonly planForm = form(
    this.draft,
    (path) => {
      // Mirrors `CreateSubscriptionPlanCommandValidator` and `UpdateSubscriptionPlanCommandValidator`,
      // which agree field for field.
      requiredWhenTouched(path.name);
      maxLength(path.name, 100);

      requiredWhenTouched(path.pricePerSeat);
      // The server says `GreaterThan(0m)`; a cent is the smallest amount a two-decimal currency
      // input can produce. The old form's floor of 1 was its own invention and rejected valid prices.
      min(path.pricePerSeat, 0.01);

      // Empty means unlimited, which is why there is no `required` here — the server's own rule is
      // `GreaterThan(0).When(DefaultProductLimit.HasValue)`.
      min(path.defaultProductLimit, 1);

      // No rule on the module boxes: every combination is legal, and `Core` is added on save.
    },
    {
      submission: {
        action: async (field) => {
          const { name, pricePerSeat, defaultProductLimit, modules } = this.draft();

          const shared = {
            name,
            enabledModules: this.enabledModulesOf(modules),
            // Non-null by validation — `submit()` touches the tree before it reads validity.
            pricePerSeat: pricePerSeat!,
            defaultProductLimit,
          };

          const plan = this.editing();

          if (plan) {
            const command: UpdateSubscriptionPlanCommand = { ...shared, id: plan.id };

            const failure = await submitToApi(field, (o) => this.api.update(plan.id, command, o));
            if (failure) return failure;

            this.toast.success(this.t('plans.updateSuccess'));
          } else {
            const command: CreateSubscriptionPlanCommand = shared;

            const failure = await submitToApi(field, (o) => this.api.create(command, o));
            if (failure) return failure;

            this.toast.success(this.t('plans.createSuccess'));
          }

          this.dialogVisible.set(false);
          this.plansResource.reload();
          return undefined;
        },
      },
    },
  );

  protected openCreate(): void {
    this.editing.set(null);
    this.dialogVisible.set(true);
  }

  protected openEdit(plan: SubscriptionPlanDto): void {
    this.editing.set(plan);
    this.dialogVisible.set(true);
  }

  protected toggleActive(plan: SubscriptionPlanDto): void {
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

  /** Always `Core`, plus the ticked boxes, plus whatever this screen cannot show. */
  private enabledModulesOf(modules: Record<OptionalModule, boolean>): string {
    return ['Core', ...ALL_MODULES.filter((m) => modules[m]), ...this.unknownFlags()].join(', ');
  }
}
