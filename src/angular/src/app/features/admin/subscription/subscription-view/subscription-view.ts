import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  LOCALE_ID,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  BillingCycle,
  CancelSubscriptionCommand,
  CreateSubscriptionCommand,
  PaymentMethod,
  RecordPaymentCommand,
  SetTenantVipCommand,
  SubscriptionPlanDto,
  SubscriptionPlansClient,
  SubscriptionsClient,
  TenantsClient,
  UndoCancellationCommand,
  UpdateSubscriptionCommand,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERROR_TOAST } from '@core/interceptors/error/error.interceptor';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { CreditBalanceCard } from '@features/admin/subscription/subscription-view/credit-balance-card/credit-balance-card';
import { CreditWallet } from '@features/admin/subscription/subscription-view/credit-wallet/credit-wallet';
import { CreditWalletStore } from '@features/admin/subscription/subscription-view/credit-wallet/credit-wallet.store';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { DialogHeader, PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { Checkbox } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { RadioButton } from 'primeng/radiobutton';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TabsModule } from 'primeng/tabs';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { TooltipModule } from 'primeng/tooltip';
import { distinctUntilChanged, filter, finalize, map, of } from 'rxjs';
import {
  getAccessLevelDisplay,
  getBillingCycleLabel,
  getDaysUntilExpiryDisplay,
  getPaymentMethodLabel,
  getPlanDisplay,
  getSubscriptionStatusDisplay,
} from '../subscription.utils';

/**
 * Unified subscription component - handles both display and management
 * Can be used standalone as page or wrapped in p-dialog for modal mode
 * Pattern: Similar to user-management (isModal input controls behavior)
 *
 * Features:
 * - Role-based tabs (TenantAdmin: read-only | SuperAdmin: full control)
 * - Create subscription, record payment, upgrade plan, cancel subscription
 */
@Component({
  selector: 'app-subscription-view',
  imports: [
    NgTemplateOutlet,
    AppCurrencyPipe,
    ReactiveFormsModule,
    DatePipe,
    ButtonModule,
    Card,
    Checkbox,
    DialogModule,
    InputNumber,
    InputText,
    Message,
    RadioButton,
    Select,
    Skeleton,
    TableModule,
    TabsModule,
    Tag,
    Textarea,
    FloatLabel,
    UsageIndicator,
    CreditWallet,
    CreditBalanceCard,
    PageHeader,
    DialogHeader,
    TooltipModule,
  ],
  templateUrl: './subscription-view.html',
  styleUrl: './subscription-view.css',
  providers: [CreditWalletStore],
})
export class SubscriptionView {
  private readonly client = inject(SubscriptionsClient);
  private readonly plansClient = inject(SubscriptionPlansClient);
  private readonly tenantsClient = inject(TenantsClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly confirmation = inject(ConfirmDialogHelper);
  private readonly fb = inject(NonNullableFormBuilder);
  /** App locale (bootstrap-resolved to the active language) for locale-aware currency inputs. */
  protected readonly locale = inject(LOCALE_ID);
  private readonly destroyRef = inject(DestroyRef);
  readonly sessionStore = inject(SessionStore);
  protected readonly creditWalletStore = inject(CreditWalletStore);
  protected readonly t = injectT();

  isModal = input<boolean>(false);
  tenantId = input<number | undefined>(undefined); // Required for modal mode, auto-derived for page mode
  protected readonly currentIsVip = computed(() => this.subscription()?.isVip ?? false);
  protected readonly isVipLoading = signal(false);
  visible = model<boolean>(false); // For modal mode
  succeeded = output<void>();

  // State
  activeTab = signal(0);
  isSubmitting = signal(false);

  // Cancel reason dialog state
  cancelDialogVisible = signal(false);
  cancelReasonValue = signal('');
  isCancelSubmitting = signal(false);

  // Data fetching
  private readonly subscriptionResource = rxResource({
    params: () => [this.tenantId()],
    stream: () => {
      const tenantId = this.tenantId();

      // Don't fetch if tenantId is undefined (modal not opened yet or no tenant selected)
      if (this.sessionStore.isSuperAdmin() && tenantId == undefined) {
        return of(null);
      }

      // Use tenantId (or 0 for current user's tenant). Suppress the interceptor's auto-toast — the
      // template surfaces the failure inline via loadError() (frontend.md § API & Errors).
      return this.client.getSubscriptionByTenant(
        tenantId ?? 0,
        new HttpContext().set(SUPPRESS_ERROR_TOAST, true),
      );
    },
  });

  // Available plans (DB-driven). SuperAdmin-only endpoint, so TenantAdmin bails out.
  private readonly plansResource = rxResource({
    stream: () =>
      this.sessionStore.isSuperAdmin()
        ? this.plansClient.getAll()
        : of([] as SubscriptionPlanDto[]),
  });

  readonly plans = computed(() => this.plansResource.value() ?? []);
  readonly activePlans = computed(() => this.plans().filter((p) => p.isActive));
  private readonly plansById = computed(() => {
    const map = new Map<number, SubscriptionPlanDto>();
    for (const plan of this.plans()) map.set(plan.id, plan);
    return map;
  });

  subscription = computed(() =>
    this.subscriptionResource.hasValue() ? this.subscriptionResource.value() : null,
  );
  loading = computed(() => this.subscriptionResource.isLoading());
  /** Load failed (and not loading) — surface an error instead of the "no subscription" form. */
  readonly loadError = computed(() => this.subscriptionResource.error() !== undefined);

  // Tab configuration based on role
  tabs = computed(() => {
    const baseTabs = [
      { label: this.t('subscriptionView.tabOverview'), value: 0, icon: 'pi-home', disabled: false },
    ];

    if (this.sessionStore.isSuperAdmin()) {
      baseTabs.push(
        {
          label: this.t('subscriptionView.tabPaymentHistory'),
          value: 1,
          icon: 'pi-credit-card',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabPeriodHistory'),
          value: 2,
          icon: 'pi-calendar',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabRecordPayment'),
          value: 3,
          icon: 'pi-money-bill',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabChangePlan'),
          value: 4,
          icon: 'pi-arrow-up',
          disabled: false,
        },
        { label: this.t('subscriptionView.tabActions'), value: 5, icon: 'pi-cog', disabled: false },
      );
    }

    // AI+ (credit wallet) — available to TenantAdmin and SuperAdmin alike.
    baseTabs.push({
      label: this.t('subscriptionView.tabAiPlus'),
      value: 6,
      icon: 'pi-sparkles',
      disabled: false,
    });

    return baseTabs;
  });

  // Display data transformation (never returns null - preserves previous data during reload)
  displayData = computed(() => {
    const sub = this.subscription();
    if (!sub) return null; // Only null on initial load

    const statusDisplay = getSubscriptionStatusDisplay(this.t, sub.currentStatus);
    const planDisplay = getPlanDisplay(this.t, sub.plan);
    const daysUntilExpiryDisplay = getDaysUntilExpiryDisplay(this.t, sub.daysRemaining);
    const plansById = this.plansById();

    return {
      status: {
        value: sub.currentStatus,
        label: statusDisplay.label,
        severity: statusDisplay.severity,
      },
      plan: {
        value: sub.plan,
        label: planDisplay.label,
        severity: planDisplay.severity,
      },
      billingCycle: {
        value: sub.billingCycle,
        label: getBillingCycleLabel(this.t, sub.billingCycle),
      },
      isTrial: sub.currentPeriod?.isTrial ?? false,
      currentPeriodEnd: sub.currentPeriod?.periodEnd,
      daysUntilExpiryValue: daysUntilExpiryDisplay,
      accessLevel: {
        ...getAccessLevelDisplay(this.t, sub.accessLevel),
      },
      usage: sub.usage,
      seatCount: sub.seatCount ?? 0,
      effectivePricePerSeat: sub.effectivePricePerSeat ?? 0,
      effectiveProductLimit: sub.effectiveProductLimit ?? null,
      monthlyDiscount: sub.monthlyDiscount ?? 0,
      monthlyNet: sub.monthlyNet ?? null,
      productLimitOverride: sub.productLimitOverride ?? null,
      periods:
        sub.periods?.map((p) => {
          const planSnapshotName = plansById.get(p.planIdSnapshot)?.name;
          return {
            ...p,
            planLabel: planSnapshotName ?? this.t('subscription.plan.unspecified'),
          };
        }) ?? [],
      payments:
        sub.payments?.map((p) => ({
          ...p,
          paymentMethodLabel: getPaymentMethodLabel(this.t, p.paymentMethod),
        })) ?? [],
    };
  });

  // Forms
  createForm = this.fb.group({
    planId: [null as number | null, Validators.required],
    billingCycle: ['Monthly' as BillingCycle, Validators.required],
    seatCount: [1, [Validators.required, Validators.min(1)]],
    isTrial: [true],
    monthlyDiscount: [0, [Validators.min(0)]],
    productLimitOverride: [null as number | null],
  });

  paymentForm = this.fb.group({
    amount: [undefined as number | undefined, [Validators.required, Validators.min(1)]],
    isSupplementary: [false],
    periodCount: [1 as number | null, [Validators.required, Validators.min(1), Validators.max(36)]],
    paymentMethod: ['Manual' as PaymentMethod, Validators.required],
    transactionReference: [undefined as string | undefined],
    notes: [undefined as string | undefined],
  });

  editForm = this.fb.group({
    newPlanId: [null as number | null],
    newBillingCycle: [null as BillingCycle | null],
    newSeatCount: [1, [Validators.required, Validators.min(1)]],
    monthlyDiscount: [0, [Validators.min(0)]],
    productLimitOverride: [null as number | null],
  });

  // Options - Labels from utils (single source of truth)
  planOptions = computed(() =>
    this.activePlans().map((plan) => ({
      label: plan.name,
      value: plan.id,
      description: this.t('subscriptionView.planPriceHint', {
        price: plan.pricePerSeat.toFixed(2),
      }),
    })),
  );

  billingCycleOptions = computed(() => [
    { label: getBillingCycleLabel(this.t, 'Monthly'), value: 'Monthly' },
    { label: getBillingCycleLabel(this.t, 'Yearly'), value: 'Yearly' },
  ]);

  paymentMethods = computed(() => [
    { label: getPaymentMethodLabel(this.t, 'Manual'), value: 'Manual' },
  ]);

  maxPeriodCount = computed(() => {
    const billingCycle = this.subscription()?.billingCycle;
    return billingCycle === 'Yearly' ? 3 : 36;
  });

  private readonly paymentFormChanges = toSignal(
    this.paymentForm.valueChanges.pipe(map(() => this.paymentForm.value)),
    { initialValue: this.paymentForm.value },
  );

  paymentPreview = computed(() => {
    const sub = this.subscription();
    const formValue = this.paymentFormChanges();
    const isSupplementary = formValue.isSupplementary ?? false;
    const periodCount = formValue.periodCount ?? 1;
    const amount = formValue.amount ?? 0;

    if (!sub) return null;

    const billingCycle = sub.billingCycle;
    const isMonthly = billingCycle === 'Monthly';
    const cycleMonths = isMonthly ? 1 : 12;

    const monthlyDiscount = sub.monthlyDiscount ?? 0;
    const monthlySubtotal = sub.seatCount * sub.effectivePricePerSeat;
    const monthlyNet = sub.monthlyNet ?? Math.max(0, monthlySubtotal - monthlyDiscount);

    // Supplementary payment (upgrade difference) — no new period
    if (isSupplementary) {
      return {
        billingCycleLabel: getBillingCycleLabel(this.t, billingCycle),
        periodCount: 0,
        startDate: null,
        newEndDate: null,
        perMonth: null,
        isYearly: !isMonthly,
        isFreshStart: false,
        isSupplementary: true,
        monthlyDiscount,
        monthlySubtotal,
        monthlyNet,
      };
    }

    // Fair Billing start date + fresh-start flag are server-computed (single source of truth with
    // RecordPaymentCommand), so the preview can never drift from what a payment actually does. The
    // client only projects the end date forward by the chosen period count.
    // Parse the DateOnly string ("yyyy-MM-dd") as LOCAL midnight, matching how DatePipe renders bare
    // date strings. `new Date("2026-07-21")` would parse as UTC and display a day early in UTC− zones.
    const [sy, sm, sd] = sub.nextPeriodStartDate.split('-').map(Number);
    const startDate = new Date(sy, sm - 1, sd);

    const newEndDate = new Date(startDate);
    newEndDate.setMonth(newEndDate.getMonth() + periodCount * cycleMonths);
    // Subtract 1 day to get period end (period is inclusive)
    newEndDate.setDate(newEndDate.getDate() - 1);

    const monthlyEquivalent = isMonthly ? amount / periodCount : amount / (periodCount * 12);

    return {
      billingCycleLabel: getBillingCycleLabel(this.t, billingCycle),
      periodCount,
      startDate,
      newEndDate,
      perMonth: Number(monthlyEquivalent.toFixed(2)), // Round to 2 decimals
      isYearly: !isMonthly,
      isFreshStart: sub.isNextPeriodFreshStart,
      isSupplementary: false,
      monthlyDiscount,
      monthlySubtotal,
      monthlyNet,
    };
  });

  constructor() {
    // Keep the shared credit-wallet store's tenant in sync with this view's input,
    // so the Overview balance card and the AI+ tab read the same tenant's wallet.
    // Uses toObservable instead of effect() — effect() must not write to signals (anti-pattern).
    toObservable(this.tenantId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((id) => this.creditWalletStore.tenantId.set(id));

    // Update edit form + seat form when subscription changes
    toObservable(this.subscription)
      .pipe(
        filter((sub) => sub !== null && sub !== undefined),
        // Trigger when ID, billing cycle, or seat count changes
        distinctUntilChanged(
          (prev, curr) =>
            prev.id === curr.id &&
            prev.billingCycle === curr.billingCycle &&
            prev.seatCount === curr.seatCount,
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((sub) => {
        this.editForm.patchValue({
          newPlanId: sub.plan.planId,
          newBillingCycle: sub.billingCycle,
          newSeatCount: sub.seatCount,
          monthlyDiscount: sub.monthlyDiscount ?? 0,
          productLimitOverride: sub.productLimitOverride ?? null,
        });
        // Initial amount calculation with default periodCount (1)
        this.updatePaymentAmount(1);
      });

    // Recalculate amount when periodCount changes (direct Observable subscription)
    // Also re-trigger writeValue so p-inputnumber's modelValue signal stays in sync with user input
    // (PrimeNG modelValue only updates on programmatic writeValue, not on user keystrokes)
    this.paymentForm.controls.periodCount.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((newPeriodCount) => {
        this.updatePaymentAmount(newPeriodCount ?? 1);
      });

    // Toggle periodCount field when isSupplementary changes
    this.paymentForm.controls.isSupplementary.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((isSupplementary) => {
        const periodCountCtrl = this.paymentForm.controls.periodCount;
        if (isSupplementary) {
          periodCountCtrl.disable();
          periodCountCtrl.reset();
        } else {
          periodCountCtrl.enable();
          periodCountCtrl.setValue(1);
          this.updatePaymentAmount(1);
        }
      });
  }

  private updatePaymentAmount(periodCount: number) {
    // Supplementary payment: preserve whatever amount the admin typed.
    if (this.paymentForm.controls.isSupplementary.value) return;

    const sub = this.subscription();
    if (sub == null) return;

    // Prefer the net monthly amount (gross − flat discount).
    // Falls back to gross standardPrice for older payloads.
    const monthlyBase = sub.monthlyNet ?? sub.standardPrice;
    if (monthlyBase == null) return;

    const billingCycle = sub.billingCycle;
    const multiplier = billingCycle === 'Yearly' ? 12 : 1;
    const amount = monthlyBase * multiplier * periodCount;

    // emitEvent: true to update paymentFormChanges signal
    this.paymentForm.patchValue({ amount });
  }

  // Helper: Validate tenant ID for modal mode actions
  private validateTenantId(): boolean {
    if (this.isModal() && this.tenantId() == null) {
      this.messageHelper.error(this.t('subscriptionView.invalidTenant'));
      return false;
    }
    return true;
  }

  // Actions
  createSubscription() {
    this.createForm.markAllAsTouched();
    if (this.createForm.invalid) return;

    if (!this.validateTenantId()) return;

    const formValues = this.createForm.getRawValue();
    if (formValues.planId == null) return;

    const command: CreateSubscriptionCommand = {
      tenantId: this.tenantId() ?? 0,
      planId: formValues.planId,
      billingCycle: formValues.billingCycle,
      seatCount: formValues.seatCount,
      isTrial: formValues.isTrial,
      monthlyDiscount: formValues.monthlyDiscount,
      productLimitOverride: formValues.productLimitOverride,
    };

    this.isSubmitting.set(true);
    this.client
      .createSubscription(command)
      .pipe(finalize(() => this.isSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('subscriptionView.createSuccess'));
          this.createForm.reset();
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      });
  }

  recordPayment() {
    this.paymentForm.markAllAsTouched();
    if (this.paymentForm.invalid || !this.subscription()?.id) return;

    if (!this.validateTenantId()) return;

    const formValues = this.paymentForm.getRawValue();
    const command: RecordPaymentCommand = {
      tenantId: this.tenantId() ?? 0,
      amount: formValues.amount!,
      isSupplementary: formValues.isSupplementary,
      periodCount: formValues.isSupplementary ? 1 : (formValues.periodCount ?? 1),
      paymentMethod: formValues.paymentMethod,
      transactionReference: formValues.transactionReference,
      notes: formValues.notes,
    };

    this.isSubmitting.set(true);
    this.client
      .recordPayment(command)
      .pipe(finalize(() => this.isSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('subscriptionView.paymentRecorded'));
          this.paymentForm.reset({
            paymentMethod: 'Manual',
            isSupplementary: false,
            periodCount: 1,
          });
          this.paymentForm.controls.periodCount.enable();
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      });
  }

  upgradePlan() {
    this.editForm.markAllAsTouched();
    if (this.editForm.invalid) return;
    if (!this.subscription()?.id) return;
    if (!this.validateTenantId()) return;

    const formValues = this.editForm.getRawValue();

    const command: UpdateSubscriptionCommand = {
      tenantId: this.tenantId() ?? 0,
      newPlanId: formValues.newPlanId,
      newBillingCycle: formValues.newBillingCycle,
      newSeatCount: formValues.newSeatCount,
      monthlyDiscount: formValues.monthlyDiscount,
      productLimitOverride: formValues.productLimitOverride,
    };

    this.isSubmitting.set(true);
    this.client
      .updateSubscription(command)
      .pipe(finalize(() => this.isSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(this.t('subscriptionView.updateSuccess'));
          this.subscriptionResource.reload();
          this.succeeded.emit();
          // Don't reset form - constructor will repopulate it after reload
        },
      });
  }

  cancelSubscription() {
    const sub = this.subscription();
    if (!sub?.id) return;
    if (!this.validateTenantId()) return;

    this.cancelReasonValue.set('');
    this.cancelDialogVisible.set(true);
  }

  onCancelReasonInput(event: Event): void {
    this.cancelReasonValue.set((event.target as HTMLTextAreaElement).value);
  }

  submitCancelSubscription() {
    if (!this.validateTenantId()) return;
    const tenantId = this.tenantId() ?? 0;
    const reason = this.cancelReasonValue().trim() || undefined;

    const command: CancelSubscriptionCommand = { tenantId, reason };

    this.isCancelSubmitting.set(true);
    this.client
      .cancelSubscription(command)
      .pipe(finalize(() => this.isCancelSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.cancelDialogVisible.set(false);
          this.messageHelper.success(this.t('subscriptionView.cancelSuccess'));
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      });
  }

  undoCancellation() {
    if (!this.validateTenantId()) return;
    const tenantId = this.tenantId() ?? 0;

    const command: UndoCancellationCommand = { tenantId };

    this.confirmation.confirmAction(() => this.client.undoCancellation(command), {
      header: this.t('subscriptionView.undoCancellationTitle'),
      message: this.t('subscriptionView.undoCancellationConfirm'),
      icon: 'pi pi-undo',
      acceptSeverity: 'warn',
      successMessage: this.t('subscriptionView.undoCancellationSuccess'),
      onSuccess: () => {
        this.subscriptionResource.reload();
        this.succeeded.emit();
      },
    });
  }

  toggleVip(): void {
    const tenantId = this.tenantId();
    if (tenantId == null) return;

    const newIsVip = !this.currentIsVip();
    const command: SetTenantVipCommand = { tenantId, isVip: newIsVip };

    this.isVipLoading.set(true);
    this.tenantsClient
      .setTenantVip(tenantId, command)
      .pipe(finalize(() => this.isVipLoading.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success(
            this.t(newIsVip ? 'tenantList.vipSetSuccess' : 'tenantList.vipRemovedSuccess'),
          );
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
        error: () => this.messageHelper.error(this.t('tenantList.vipToggleError')),
      });
  }
}
