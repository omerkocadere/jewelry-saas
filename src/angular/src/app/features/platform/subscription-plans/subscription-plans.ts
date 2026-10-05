import { Component, computed, inject, linkedSignal, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength } from '@angular/forms/signals';
import type {
  CreateSubscriptionPlanCommand,
  SubscriptionPlanDto,
  UpdateSubscriptionPlanCommand,
} from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { TENANT_MODULES, type TenantModule } from '@core/constants';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM, atLeast, requiredWhenTouched, submitToApi } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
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
import { moduleBoxes, selectedModules, unknownModules } from './plan-modules';

interface PlanFormModel {
  name: string;
  pricePerSeat: number | null;
  defaultProductLimit: number | null;
  /**
   * One box per module — a plan is the counter, the online orders, or both. Named for the command's
   * property, so the server's refusal of a plan with neither lands under the boxes, not on the form.
   */
  enabledModules: Record<TenantModule, boolean>;
}

@Component({
  selector: 'app-subscription-plans',
  templateUrl: './subscription-plans.html',
  imports: [
    AppDialog,
    SettlementPipe,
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

  protected readonly modules = TENANT_MODULES;

  protected readonly plansResource = rxResource({ stream: () => this.api.getAll() });
  protected readonly plansLoaded = computed(() => this.plansResource.hasValue());
  protected readonly plans = valueOr(this.plansResource, [] as SubscriptionPlanDto[]);

  protected readonly dialogVisible = signal(false);
  /** The plan being edited, or `null` to create one. */
  private readonly editing = signal<SubscriptionPlanDto | null>(null);
  protected readonly isEditMode = computed(() => this.editing() !== null);

  /** Modules the server sent that this screen has no box for — see {@link unknownModules}. */
  private readonly carriedModules = computed(() =>
    unknownModules(this.editing()?.enabledModules ?? []),
  );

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
        // A new plan starts on the counter — the plan most shops buy; the online orders are the add.
        enabledModules: moduleBoxes(plan?.enabledModules ?? ['Core']),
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
      //
      // `atLeast`, not `min`, here and on the limit below: `min` also hands the bound to the box,
      // which turns a typed 0 into the bound as focus leaves it — a plan priced at a cent a seat, or
      // limited to one product, that nobody typed. Each box keeps `[min]="0"`, which only keeps the
      // minus sign out.
      atLeast(path.pricePerSeat, 0.01);

      // Empty means unlimited, which is why there is no `required` here — the server's own rule is
      // `GreaterThan(0).When(DefaultProductLimit.HasValue)`.
      atLeast(path.defaultProductLimit, 1);

      // No client rule on the module boxes: the one illegal combination — neither ticked — goes out as
      // an empty list, is refused by the server, and its message lands on the field's own error, under
      // the boxes.
    },
    {
      submission: {
        action: async (field) => {
          const { name, pricePerSeat, defaultProductLimit, enabledModules } = this.draft();

          const shared = {
            name,
            enabledModules: selectedModules(enabledModules, this.carriedModules()),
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
}
