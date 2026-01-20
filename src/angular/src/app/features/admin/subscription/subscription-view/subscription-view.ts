import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource, takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  BillingCycle,
  Client,
  CreateSubscriptionCommand,
  PaymentMethod,
  RecordPaymentRequest,
  SubscriptionPlan,
  UpgradeSubscriptionRequest,
} from '@core/api/api-client';
import { ConfirmationHelper, MessageHelper } from '@core/services';
import { SessionStore } from '@core/state';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { DialogHeaderComponent, PageHeaderComponent } from '@shared/ui';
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
import { distinctUntilChanged, filter, finalize, map, of } from 'rxjs';
import {
  getBillingCycleLabel,
  getDaysUntilExpiryDisplay,
  getPaymentMethodLabel,
  getSubscriptionPlanDisplay,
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
    CommonModule,
    ReactiveFormsModule,
    DatePipe,
    DecimalPipe,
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
    PageHeaderComponent,
    DialogHeaderComponent,
  ],
  templateUrl: './subscription-view.html',
  styleUrl: './subscription-view.css',
})
export class SubscriptionView {
  private readonly client = inject(Client);
  private readonly messageHelper = inject(MessageHelper);
  private readonly confirmation = inject(ConfirmationHelper);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);
  readonly sessionStore = inject(SessionStore);

  isModal = input<boolean>(false);
  tenantId = input<number | undefined>(undefined); // Required for modal mode, auto-derived for page mode
  visible = model<boolean>(false); // For modal mode
  succeeded = output<void>();

  // State
  activeTab = signal(0);
  isSubmitting = signal(false);

  // Data fetching
  private readonly subscriptionResource = rxResource({
    stream: () => {
      const tenantId = this.tenantId();

      // Don't fetch if tenantId is undefined (modal not opened yet or no tenant selected)
      if (tenantId == undefined) {
        return of(null);
      }

      // Use tenantId (or 0 for current user's tenant)
      return this.client.getSubscriptionByTenant(tenantId ?? 0);
    },
  });

  subscription = computed(() =>
    this.subscriptionResource.hasValue() ? this.subscriptionResource.value() : null,
  );
  loading = computed(() => this.subscriptionResource.isLoading());

  // Tab configuration based on role
  tabs = computed(() => {
    const sub = this.subscription();
    const hasSubscription = !!sub?.subscription;

    const baseTabs = [
      { label: 'Genel Bakış', value: 0, icon: 'pi-home', disabled: false },
      { label: 'Ödeme Geçmişi', value: 1, icon: 'pi-credit-card', disabled: false },
    ];

    if (this.sessionStore.isSuperAdmin()) {
      baseTabs.push(
        {
          label: 'Dönem Geçmişi',
          value: 2,
          icon: 'pi-calendar',
          disabled: false,
        },
        {
          label: 'Abonelik Oluştur',
          value: 3,
          icon: 'pi-plus',
          disabled: hasSubscription,
        },
        {
          label: 'Ödeme Kaydet',
          value: 4,
          icon: 'pi-money-bill',
          disabled: false,
        },
        {
          label: 'Plan Değiştir',
          value: 5,
          icon: 'pi-arrow-up',
          disabled: false,
        },
        { label: 'İşlemler', value: 6, icon: 'pi-cog', disabled: false },
      );
    }

    return baseTabs;
  });

  // Display data transformation
  displayData = computed(() => {
    const sub = this.subscription();
    if (!sub) return null;

    const statusDisplay = getSubscriptionStatusDisplay(sub.currentStatus);
    const planDisplay = getSubscriptionPlanDisplay(sub.subscription?.plan);
    const daysUntilExpiryDisplay = getDaysUntilExpiryDisplay(sub.daysUntilExpiry);

    return {
      status: {
        value: sub.currentStatus,
        label: statusDisplay.label,
        severity: statusDisplay.severity,
      },
      plan: {
        value: sub.subscription?.plan,
        label: planDisplay.label,
        severity: planDisplay.severity,
      },
      billingCycle: {
        value: sub.subscription?.billingCycle,
        label: getBillingCycleLabel(sub.subscription?.billingCycle),
      },
      isTrial: sub.currentPeriod?.isTrial ?? false,
      currentPeriodStart: sub.currentPeriod?.periodStart,
      currentPeriodEnd: sub.currentPeriod?.periodEnd,
      gracePeriodEnd: sub.currentPeriod?.gracePeriodEnd,
      monthlyPrice: sub.currentPeriod?.amount,
      daysUntilExpiry: sub.daysUntilExpiry,
      daysUntilExpiryValue: daysUntilExpiryDisplay,
      accessLevel: sub.accessLevel,
      usage: sub.usage,
      periods:
        sub.periods?.map((p) => {
          const periodPlanDisplay = getSubscriptionPlanDisplay(p.planSnapshot);
          return {
            ...p,
            planLabel: periodPlanDisplay.label,
          };
        }) ?? [],
      payments:
        sub.payments?.map((p) => ({
          ...p,
          paymentMethodLabel: getPaymentMethodLabel(p.paymentMethod),
        })) ?? [],
    };
  });

  // Forms
  createForm = this.fb.group({
    plan: ['Basic' as SubscriptionPlan, Validators.required],
    billingCycle: ['Monthly' as BillingCycle, Validators.required],
    isTrial: [false],
  });

  paymentForm = this.fb.group({
    amount: [undefined as number | undefined, [Validators.required, Validators.min(1)]],
    periodCount: [1, [Validators.required, Validators.min(1), Validators.max(36)]],
    paymentMethod: ['Manual' as PaymentMethod, Validators.required],
    transactionReference: [undefined as string | undefined],
    notes: [undefined as string | undefined],
  });

  upgradeForm = this.fb.group({
    newPlan: [null as SubscriptionPlan | null],
    newBillingCycle: [null as BillingCycle | null],
  });

  // Options - Labels from utils (single source of truth)
  planOptions: { label: string; value: SubscriptionPlan; description: string }[] = [
    {
      label: getSubscriptionPlanDisplay('Basic').label,
      value: 'Basic',
      description: '1 kullanıcı, 1 mağaza, 100 ürün',
    },
    {
      label: getSubscriptionPlanDisplay('Pro').label,
      value: 'Pro',
      description: '5 kullanıcı, 3 mağaza, 1000 ürün',
    },
    {
      label: getSubscriptionPlanDisplay('Enterprise').label,
      value: 'Enterprise',
      description: 'Sınırsız kullanıcı, mağaza ve ürün',
    },
  ];

  billingCycleOptions: { label: string; value: BillingCycle }[] = [
    { label: getBillingCycleLabel('Monthly'), value: 'Monthly' },
    { label: getBillingCycleLabel('Yearly'), value: 'Yearly' },
  ];

  paymentMethods: { label: string; value: PaymentMethod }[] = [
    { label: 'Manuel Giriş', value: 'Manual' },
  ];

  maxPeriodCount = computed(() => {
    const billingCycle = this.subscription()?.subscription.billingCycle;
    return billingCycle === 'Yearly' ? 3 : 36;
  });

  private readonly paymentFormChanges = toSignal(
    this.paymentForm.valueChanges.pipe(map(() => this.paymentForm.value)),
    { initialValue: this.paymentForm.value },
  );

  paymentPreview = computed(() => {
    const sub = this.subscription();
    const formValue = this.paymentFormChanges();
    const periodCount = formValue.periodCount ?? 1;
    const amount = formValue.amount ?? 0;

    if (!sub) return null;

    const billingCycle = sub.subscription.billingCycle;
    const isMonthly = billingCycle === 'Monthly';
    const cycleMonths = isMonthly ? 1 : 12;

    // ✅ Start from paidUntilDate (end of all paid periods)
    // If paidUntilDate is not available, use currentPeriod.periodEnd as fallback
    // If neither is available, return null (no reliable base date for calculation)
    const baseDateString = sub.paidUntilDate ?? sub.currentPeriod?.periodEnd ?? null;
    if (!baseDateString) {
      // No reliable base date available for payment preview
      return null;
    }
    const startDate = new Date(baseDateString);

    const newEndDate = new Date(startDate);
    newEndDate.setMonth(newEndDate.getMonth() + periodCount * cycleMonths);

    const monthlyEquivalent = isMonthly ? amount / periodCount : amount / (periodCount * 12);

    return {
      billingCycleLabel: getBillingCycleLabel(billingCycle), // ✅ Use util function
      periodCount,
      newEndDate: newEndDate,
      perMonth: monthlyEquivalent,
      isYearly: !isMonthly,
    };
  });

  constructor() {
    //subscription data to forms (signal → form)
    toObservable(this.subscription)
      .pipe(
        filter((sub) => sub !== null && sub !== undefined),
        distinctUntilChanged((prev, curr) => prev.subscription.id === curr.subscription.id),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((sub) => {
        if (sub.standardPrice) {
          this.paymentForm.patchValue({ amount: sub.standardPrice });
        }
        if (sub.subscription) {
          this.upgradeForm.patchValue({
            newPlan: sub.subscription.plan,
            newBillingCycle: sub.subscription.billingCycle,
          });
        }
      });
  }

  // Helper: Validate tenant ID for modal mode actions
  private validateTenantId(): boolean {
    if (this.isModal() && this.tenantId() == null) {
      this.messageHelper.error('Geçersiz tenant ID');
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
    const command: CreateSubscriptionCommand = {
      tenantId: this.tenantId() ?? 0,
      ...formValues,
    };

    this.isSubmitting.set(true);
    this.client
      .createSubscription(command)
      .pipe(finalize(() => this.isSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success('Abonelik oluşturuldu');
          this.createForm.reset();
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      });
  }

  recordPayment() {
    this.paymentForm.markAllAsDirty();
    if (this.paymentForm.invalid || !this.subscription()?.subscription.id) return;

    if (!this.validateTenantId()) return;

    const formValues = this.paymentForm.value;
    const request: RecordPaymentRequest = {
      tenantId: this.tenantId() ?? 0,
      amount: formValues.amount!,
      periodCount: formValues.periodCount ?? 1,
      paymentMethod: formValues.paymentMethod!,
      transactionReference: formValues.transactionReference,
      notes: formValues.notes,
    };

    this.isSubmitting.set(true);
    this.client
      .recordPayment(request)
      .pipe(finalize(() => this.isSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success('Ödeme kaydedildi');
          this.paymentForm.reset({ paymentMethod: 'Manual' });
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      });
  }

  upgradePlan() {
    if (!this.upgradeForm.value.newPlan && !this.upgradeForm.value.newBillingCycle) {
      this.messageHelper.error('En az bir değişiklik yapılmalıdır (Plan veya Faturalama Döngüsü)');
      return;
    }

    if (!this.subscription()?.subscription?.id) return;

    if (!this.validateTenantId()) return;

    const request: UpgradeSubscriptionRequest = {
      tenantId: this.tenantId() ?? 0,
      newPlan: this.upgradeForm.value.newPlan!,
      newBillingCycle: this.upgradeForm.value.newBillingCycle!,
    };

    this.isSubmitting.set(true);
    this.client
      .upgradeSubscription(request)
      .pipe(finalize(() => this.isSubmitting.set(false)))
      .subscribe({
        next: () => {
          this.messageHelper.success('Abonelik güncellendi');
          this.upgradeForm.reset();
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      });
  }

  cancelSubscription() {
    const sub = this.subscription();
    if (!sub?.subscription?.id) return;

    if (!this.validateTenantId()) return;

    this.confirmation.confirm(
      () =>
        this.client.cancelSubscription({
          tenantId: this.tenantId() ?? 0,
          reason: 'Admin tarafından iptal edildi',
        }),
      {
        header: 'Abonelik İptal',
        message: 'Abonelik dönem sonunda iptal edilecek. Devam edilsin mi?',
        icon: 'pi pi-exclamation-triangle',
        acceptSeverity: 'danger',
        successMessage: 'Abonelik iptal edildi',
        onSuccess: () => {
          this.subscriptionResource.reload();
          this.succeeded.emit();
        },
      },
    );
  }
}
