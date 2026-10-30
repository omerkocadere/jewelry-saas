import { DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  LOCALE_ID,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { disabled, form, maxLength, type TreeValidationResult } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type {
  BillingCycle,
  CancelSubscriptionCommand,
  CreateSubscriptionCommand,
  PaymentMethod,
  RecordPaymentCommand,
  SubscriptionPlanDto,
  UpdateSubscriptionCommand,
} from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { SubscriptionsService } from '@core/api/subscriptions/subscriptions.service';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { CreditBalanceCard } from '@features/admin/subscription/subscription-view/credit-balance-card/credit-balance-card';
import { CreditWallet } from '@features/admin/subscription/subscription-view/credit-wallet/credit-wallet';
import { CreditWalletStore } from '@features/admin/subscription/subscription-view/credit-wallet/credit-wallet.store';
import {
  leastAmountOf,
  maxPeriodCountOf,
  MIN_PERIOD_COUNT,
  periodProjection,
} from '@features/admin/subscription/subscription-view/payment-terms';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { atLeast, atMost, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { AppDialog, EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Checkbox } from 'primeng/checkbox';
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

import { lastValueFrom } from 'rxjs';
import {
  getAccessLevelDisplay,
  getBillingCycleLabel,
  getBillingCycleOptions,
  getDaysUntilExpiryDisplay,
  getPaymentMethodLabel,
  getPlanDisplay,
  getSubscriptionStatusDisplay,
} from '../subscription.utils';

/**
 * Structural equality for the change-plan form's seed — a flat object of primitives.
 *
 * It is what makes that seed a derivation instead of a wipe. Every refetch hands back a fresh DTO,
 * so a seed compared by reference is "new" on every `reloadAndNotify()` — and a VIP toggle from the
 * Actions tab or an undo-cancellation would silently discard whatever was typed in the Change-plan
 * tab. Compared by value, a reload only re-seeds when the server state the form mirrors actually
 * moved.
 *
 * The record-payment form has no use for it: its seed is the tenant and the opening, never the DTO,
 * so a refetch is not a change of seed at all.
 */
const sameSeed = (a: Record<string, unknown>, b: Record<string, unknown>): boolean =>
  Object.keys(a).every((key) => a[key] === b[key]);

/**
 * Tab indices, named once so every consumer — the `tabs` list below, each `p-tabpanel [value]` in
 * the template, and the `?tab=` slug — reads off the same symbol instead of trusting that a matching
 * literal, typed separately in each of those places, still agrees with the rest.
 */
const OVERVIEW_TAB = 0;
const PAYMENT_HISTORY_TAB = 1;
const PERIOD_HISTORY_TAB = 2;
const RECORD_PAYMENT_TAB = 3;
const CHANGE_PLAN_TAB = 4;
const ACTIONS_TAB = 5;
/** AI Studio sends a jeweler straight here rather than to a page where they still have to find the
 *  right tab, which is why this one (and only this one) also gets a `?tab=` slug, below. */
const AI_PLUS_TAB = 6;

/** The only tab worth a URL. The rest are reached by clicking, and an index in a link would rot the
 *  moment the role-dependent tab list is reordered. */
const AI_PLUS_SLUG = 'ai-plus';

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
    AppDialog,
    ButtonDirective,
    Card,
    Checkbox,
    CreditBalanceCard,
    CreditWallet,
    DatePipe,
    EmptyState,
    FloatLabel,
    InputNumber,
    InputText,
    LoadError,
    Message,
    NgTemplateOutlet,
    PageHeader,
    RadioButton,
    RouterLink,
    Select,
    SettlementPipe,
    SIGNAL_FORM,
    Skeleton,
    TableModule,
    TabsModule,
    Tag,
    Textarea,
    UsageIndicator,
  ],
  templateUrl: './subscription-view.html',
  styleUrl: './subscription-view.css',
  providers: [CreditWalletStore],
})
export class SubscriptionView {
  private readonly client = inject(SubscriptionsService);
  private readonly plansClient = inject(SubscriptionPlansService);
  private readonly tenantsClient = inject(TenantsService);
  private readonly messageHelper = inject(ToastHelper);
  private readonly confirmation = inject(ConfirmDialogHelper);
  /** App locale (bootstrap-resolved to the active language) for locale-aware currency inputs. */
  protected readonly locale = inject(LOCALE_ID);
  readonly sessionStore = inject(SessionStore);
  protected readonly creditWalletStore = inject(CreditWalletStore);
  protected readonly t = injectT();

  isModal = input<boolean>(false);
  tenantId = input<number | undefined>(undefined); // Required for modal mode, auto-derived for page mode
  protected readonly currentIsVip = computed(() => this.subscription()?.isVip ?? false);
  protected readonly isVipLoading = signal(false);
  protected readonly vipIconClass = computed(() => {
    if (this.isVipLoading()) return 'pi pi-spin pi-spinner';
    return this.currentIsVip() ? 'pi pi-star-fill' : 'pi pi-star';
  });
  visible = model<boolean>(false); // For modal mode
  succeeded = output<void>();

  /**
   * Deep link to a tab — `/admin/subscription?tab=ai-plus`. Bound from the query string by
   * `withComponentInputBinding()` when this view is routed; left undefined in modal mode, where the
   * host page owns the URL and Overview is the right landing.
   */
  readonly tab = input<string>();

  // Exposed so the template's `p-tabpanel [value]` bindings name a tab instead of repeating its index.
  protected readonly overviewTab = OVERVIEW_TAB;
  protected readonly paymentHistoryTab = PAYMENT_HISTORY_TAB;
  protected readonly periodHistoryTab = PERIOD_HISTORY_TAB;
  protected readonly recordPaymentTab = RECORD_PAYMENT_TAB;
  protected readonly changePlanTab = CHANGE_PLAN_TAB;
  protected readonly actionsTab = ACTIONS_TAB;
  /** The template's own name for {@link AI_PLUS_TAB} — read only for the `p-tabpanel [value]` it names. */
  protected readonly aiPlusTab = AI_PLUS_TAB;

  /**
   * Seeded from the link, then owned by the user — clicking a tab must not be undone by the URL it
   * arrived on. `<number>` explicitly: inferred, the two constants narrow it to `0 | 6` and
   * `onTabChange` can no longer write the value `p-tabs` hands back.
   */
  activeTab = linkedSignal<number>(() =>
    this.tab() === AI_PLUS_SLUG && this.creditWalletStore.available() ? AI_PLUS_TAB : OVERVIEW_TAB,
  );
  cancelDialogVisible = signal(false);

  /** `p-tabs` emits `string | number | undefined`; these tabs are indexed, so narrow it here rather
   * than silencing the mismatch with `$any` in the template — which was hiding the `undefined`. */
  protected onTabChange(value: string | number | undefined): void {
    if (value === undefined) return;
    this.activeTab.set(Number(value));
  }

  /** Any of the four forms is mid-request — the tabs lock so a save cannot be navigated away from. */
  protected readonly isSubmitting = computed(
    () =>
      this.createForm().submitting() ||
      this.paymentForm().submitting() ||
      this.editForm().submitting() ||
      this.cancelForm().submitting(),
  );

  // Data fetching. Both resources gate in `params`: undefined leaves them idle with no request.
  // Gating inside `stream` would not work here anyway — `stream` runs untracked, so a role change
  // (impersonation start/stop) would never be picked up.
  private readonly subscriptionResource = rxResource({
    // A SuperAdmin with no tenant selected (modal not opened yet) has nothing to ask for.
    // Everyone else uses 0, which the backend resolves to their own tenant from auth claims.
    params: () => {
      const tenantId = this.tenantId();
      if (this.sessionStore.isSuperAdmin() && tenantId == undefined) return undefined;
      return tenantId ?? 0;
    },
    // Suppress the interceptor's auto-toast — the template surfaces the failure inline via
    // loadError() (frontend.md § API & Errors).
    stream: ({ params: tenantId }) =>
      this.client.getSubscriptionByTenant(tenantId, suppressErrors()),
  });

  // Available plans (DB-driven). SuperAdmin-only endpoint, so nobody else asks.
  private readonly plansResource = rxResource({
    // The catalog is global, so the role is the only dependency — no tenant id here, or every
    // tenant switch would refetch the same list.
    params: () => (this.sessionStore.isSuperAdmin() ? true : undefined),
    stream: () => this.plansClient.getAll(),
  });

  readonly plans = computed<SubscriptionPlanDto[]>(() =>
    this.plansResource.hasValue() ? this.plansResource.value() : [],
  );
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

  reloadSubscription(): void {
    this.subscriptionResource.reload();
  }

  // Tab configuration based on role
  tabs = computed(() => {
    const baseTabs = [
      {
        label: this.t('subscriptionView.tabOverview'),
        value: OVERVIEW_TAB,
        icon: 'pi-home',
        disabled: false,
      },
    ];

    if (this.sessionStore.isSuperAdmin()) {
      baseTabs.push(
        {
          label: this.t('subscriptionView.tabPaymentHistory'),
          value: PAYMENT_HISTORY_TAB,
          icon: 'pi-credit-card',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabPeriodHistory'),
          value: PERIOD_HISTORY_TAB,
          icon: 'pi-calendar',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabRecordPayment'),
          value: RECORD_PAYMENT_TAB,
          icon: 'pi-money-bill',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabChangePlan'),
          value: CHANGE_PLAN_TAB,
          icon: 'pi-arrow-up',
          disabled: false,
        },
        {
          label: this.t('subscriptionView.tabActions'),
          value: ACTIONS_TAB,
          icon: 'pi-cog',
          disabled: false,
        },
      );
    }

    // AI+ (credit wallet) — TenantAdmin and SuperAdmin alike, on a plan that has a wallet at all.
    if (this.creditWalletStore.available()) {
      baseTabs.push({
        label: this.t('subscriptionView.tabAiPlus'),
        value: AI_PLUS_TAB,
        icon: 'pi-sparkles',
        disabled: false,
      });
    }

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
      effectiveProductLimit: sub.effectiveProductLimit ?? null,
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

  // ── Create subscription ───────────────────────────────────────────────────
  private readonly create = signal({
    planId: null as number | null,
    billingCycle: 'Monthly' as BillingCycle,
    seatCount: 1,
    isTrial: true,
    productLimitOverride: null as number | null,
  });

  readonly createForm = form(
    this.create,
    (path) => {
      requiredWhenTouched(path.planId);
      requiredWhenTouched(path.seatCount);
      // `atLeast`, not `min`, on every bound of the three forms here, and `atMost`, not `max`: those
      // also hand the bound to the box, which moves a typed figure to it as focus leaves — a
      // subscription of 0 seats saved as 1, a payment for 99 periods recorded as 36 — and the form
      // then validates the moved figure. Each box keeps `[min]="0"`, which only keeps the minus sign
      // out. The product limit has no box on this form; it is bounded the way the change-plan form's
      // is, so a box added for it inherits no clamp.
      atLeast(path.seatCount, 1);
      atLeast(path.productLimitOverride, 1);

      // No rule on billingCycle: it is a two-option radio group seeded to Monthly, so it cannot be
      // emptied and a `required` here could never fire.
    },
    {
      submission: {
        action: async (field) => {
          const noTenant = this.missingTenant();
          if (noTenant) return noTenant;

          const value = this.create();
          const command: CreateSubscriptionCommand = {
            tenantId: this.tenantId() ?? 0,
            // Non-null by validation — `submit()` touches the tree before it reads validity.
            planId: value.planId!,
            billingCycle: value.billingCycle,
            seatCount: value.seatCount,
            isTrial: value.isTrial,
            productLimitOverride: value.productLimitOverride,
          };

          const failure = await submitToApi(field, (o) =>
            this.client.createSubscription(command, o),
          );
          if (failure) return failure;

          this.messageHelper.success(this.t('subscriptionView.createSuccess'));
          this.reloadAndNotify();
          return undefined;
        },
      },
    },
  );

  // ── Record payment ────────────────────────────────────────────────────────
  /**
   * A payment not yet typed. The amount starts empty, not at a figure: every tenant is on a price of
   * its own, so there is none to suggest — and a box that arrives filled is saved by habit, which
   * opens a period at an amount nobody agreed. A tenant that pays nothing is a typed 0.
   */
  private static blankPayment() {
    return {
      amount: null as number | null,
      isSupplementary: false,
      periodCount: 1 as number | null,
      paymentMethod: 'Manual' as PaymentMethod,
      transactionReference: '',
      notes: '',
    };
  }

  /**
   * Blank again for every tenant and every opening. The dialog stays mounted between tenants, so a form
   * that only held what was typed would show the next tenant the last one's amount, typed and waiting.
   * A reload of the same tenant — a VIP toggle, an undone cancellation — leaves it as typed; going back
   * to blank after a save is the save's own job, below.
   */
  private readonly payment = linkedSignal({
    source: () => ({ tenant: this.tenantId(), open: this.visible() }),
    computation: () => SubscriptionView.blankPayment(),
  });

  readonly paymentForm = form(
    this.payment,
    (path) => {
      // The amount is the admin's to say and the server records it as said: nothing computes what a
      // tenant pays. Nothing for a period (a tenant that pays nothing), no less than 1 for money added
      // to a period already open.
      requiredWhenTouched(path.amount);
      atLeast(path.amount, () => leastAmountOf(this.payment().isSupplementary));

      requiredWhenTouched(path.periodCount);
      atLeast(path.periodCount, MIN_PERIOD_COUNT);
      atMost(path.periodCount, () => this.maxPeriodCount());
      // A supplementary payment settles an upgrade difference, so it opens no period at all.
      // `disabled` also suppresses the rules above, which is why none of them repeat the condition.
      disabled(path.periodCount, { when: ({ valueOf }) => valueOf(path.isSupplementary) });

      requiredWhenTouched(path.paymentMethod);
      maxLength(path.transactionReference, 200);
      maxLength(path.notes, 1000);
    },
    {
      submission: {
        action: async (field) => {
          const noTenant = this.missingTenant();
          if (noTenant) return noTenant;

          const value = this.payment();
          const command: RecordPaymentCommand = {
            tenantId: this.tenantId() ?? 0,
            amount: value.amount,
            isSupplementary: value.isSupplementary,
            periodCount: value.isSupplementary ? 1 : (value.periodCount ?? 1),
            paymentMethod: value.paymentMethod,
            transactionReference: value.transactionReference || null,
            notes: value.notes || null,
          };

          const failure = await submitToApi(field, (o) => this.client.recordPayment(command, o));
          if (failure) return failure;

          this.messageHelper.success(this.t('subscriptionView.paymentRecorded'));
          this.reloadAndNotify();
          // Value *and* touched: `submit()` marked the whole tree, so putting the values back
          // without clearing touched would reopen the form already red.
          field().reset(SubscriptionView.blankPayment());
          return undefined;
        },
      },
    },
  );

  // ── Change plan ───────────────────────────────────────────────────────────
  /**
   * Seeded from the subscription and re-seeded whenever the four fields it mirrors change — the
   * reload after a successful update is what repopulates this form with the new server state, and
   * any normalization the server applied shows up here. A reload that returns those four unchanged
   * leaves the form as typed ({@link sameSeed}).
   */
  private readonly editSeed = computed(
    () => {
      const sub = this.subscription();
      return {
        newPlanId: (sub?.plan.planId ?? null) as number | null,
        newBillingCycle: (sub?.billingCycle ?? null) as BillingCycle | null,
        newSeatCount: sub?.seatCount ?? 1,
        productLimitOverride: sub?.productLimitOverride ?? null,
      };
    },
    { equal: sameSeed },
  );

  private readonly edit = linkedSignal(() => this.editSeed());

  readonly editForm = form(
    this.edit,
    (path) => {
      requiredWhenTouched(path.newSeatCount);
      atLeast(path.newSeatCount, 1);
      atLeast(path.productLimitOverride, 1);
    },
    {
      submission: {
        action: async (field) => {
          const noTenant = this.missingTenant();
          if (noTenant) return noTenant;

          const command: UpdateSubscriptionCommand = {
            tenantId: this.tenantId() ?? 0,
            ...this.edit(),
          };

          const failure = await submitToApi(field, (o) =>
            this.client.updateSubscription(command, o),
          );
          if (failure) return failure;

          this.messageHelper.success(this.t('subscriptionView.updateSuccess'));
          // No reset — the reload re-seeds `edit` with what the server now holds.
          this.reloadAndNotify();
          return undefined;
        },
      },
    },
  );

  // ── Cancel ────────────────────────────────────────────────────────────────
  private readonly cancel = linkedSignal({
    source: this.cancelDialogVisible,
    computation: () => ({ reason: '' }),
  });

  readonly cancelForm = form(
    this.cancel,
    (path) => {
      // Optional — a cancellation with no stated reason is allowed.
      maxLength(path.reason, 1000);
    },
    {
      submission: {
        action: async (field) => {
          const noTenant = this.missingTenant();
          if (noTenant) return noTenant;

          const command: CancelSubscriptionCommand = {
            tenantId: this.tenantId() ?? 0,
            reason: this.cancel().reason.trim() || null,
          };

          const failure = await submitToApi(field, (o) =>
            this.client.cancelSubscription(command, o),
          );
          if (failure) return failure;

          this.cancelDialogVisible.set(false);
          this.messageHelper.success(this.t('subscriptionView.cancelSuccess'));
          this.reloadAndNotify();
          return undefined;
        },
      },
    },
  );

  // Options - Labels from utils (single source of truth)
  planOptions = computed(() =>
    this.activePlans().map((plan) => ({
      label: plan.name,
      value: plan.id,
      // What tells two plans apart is what each opens: a plan carries no price.
      description: plan.enabledModules
        .map((module) => this.t(`plans.module.${module}`))
        .join(' + '),
    })),
  );

  billingCycleOptions = computed(() => getBillingCycleOptions(this.t));

  paymentMethods = computed<{ label: string; value: PaymentMethod }[]>(() => [
    { label: getPaymentMethodLabel(this.t, 'Manual'), value: 'Manual' },
  ]);

  maxPeriodCount = computed(() => maxPeriodCountOf(this.subscription()?.billingCycle));

  /**
   * What recording the payment in the form would do — or null where there is nothing to preview: no
   * subscription, or a count the form refuses (see {@link periodProjection}). Drawing a period for a
   * count the form will not take showed the admin, beside the refusal, a payment that cannot be
   * recorded.
   */
  paymentPreview = computed(() => {
    const sub = this.subscription();
    if (!sub) return null;

    const payment = this.payment();

    // Supplementary payment (upgrade difference) — no new period, so nothing of one to show. The
    // literal `true` / `false` is what lets the template read a period's fields only where there is one.
    if (payment.isSupplementary) return { isSupplementary: true as const, isFreshStart: false };

    // Fair Billing start date + fresh-start flag are server-computed (single source of truth with
    // RecordPaymentCommand), so the preview can never drift from what a payment actually does. The
    // client only projects the end date forward by the chosen period count.
    const projection = periodProjection(payment, sub);
    if (projection === null) return null;

    return {
      ...projection,
      isFreshStart: sub.isNextPeriodFreshStart,
      isSupplementary: false as const,
    };
  });

  constructor() {
    // Hand the store the signal once; it reads through it from then on, so the Overview balance
    // card and the AI+ tab always see this view's tenant. Nothing mirrors a value on each change —
    // there is no effect and no subscription to tear down.
    this.creditWalletStore.connectTenant(this.tenantId);
  }

  /** Modal mode is opened for one tenant; without it there is nothing to act on. */
  private tenantMissing(): boolean {
    return this.isModal() && this.tenantId() == null;
  }

  /** The form-channel wrapper of {@link tenantMissing}, for the four submit actions. */
  private missingTenant(): TreeValidationResult {
    return this.tenantMissing()
      ? { kind: 'server', message: this.t('subscriptionView.invalidTenant') }
      : undefined;
  }

  private reloadAndNotify(): void {
    this.subscriptionResource.reload();
    this.succeeded.emit();
  }

  protected openCancelDialog(): void {
    if (!this.subscription()?.id) return;
    this.cancelDialogVisible.set(true);
  }

  protected undoCancellation(): void {
    // Same guard as the four form submits; this path has no form to surface it through, so the
    // message is toasted rather than returned as a validation result.
    if (this.tenantMissing()) {
      this.messageHelper.error(this.t('subscriptionView.invalidTenant'));
      return;
    }
    const tenantId = this.tenantId() ?? 0;

    this.confirmation.confirmAction(() => this.client.undoCancellation({ tenantId }), {
      header: this.t('subscriptionView.undoCancellationTitle'),
      message: this.t('subscriptionView.undoCancellationConfirm'),
      icon: 'pi pi-undo',
      acceptSeverity: 'warn',
      successMessage: this.t('subscriptionView.undoCancellationSuccess'),
      onSuccess: () => this.reloadAndNotify(),
    });
  }

  /**
   * VIP does not refetch. It is a middleware bypass (`SubscriptionStatusMiddleware`: a VIP tenant is
   * let through whatever its subscription says) and `Subscription.GetStatusSnapshot` takes no VIP
   * argument — so of everything this view shows, the only field the toggle moves is `isVip` itself.
   * Reloading the whole subscription to learn one boolean we already know is what re-seeded the
   * Record-payment and Change-plan forms and threw away whatever was typed in them.
   *
   * The parent still gets `succeeded` — the tenant list's own VIP column is its data, not ours.
   */
  protected async toggleVip(): Promise<void> {
    const tenantId = this.tenantId();
    if (tenantId == null) return;

    const isVip = !this.currentIsVip();
    this.isVipLoading.set(true);
    this.patchIsVip(isVip);

    try {
      await lastValueFrom(this.tenantsClient.setTenantVip(tenantId, { tenantId, isVip }));
      this.messageHelper.success(
        this.t(isVip ? 'tenantList.vipSetSuccess' : 'tenantList.vipRemovedSuccess'),
      );
      this.succeeded.emit();
    } catch {
      this.patchIsVip(!isVip);
      this.messageHelper.error(this.t('tenantList.vipToggleError'));
    } finally {
      this.isVipLoading.set(false);
    }
  }

  private patchIsVip(isVip: boolean): void {
    this.subscriptionResource.update((sub) => (sub ? { ...sub, isVip } : sub));
  }
}
