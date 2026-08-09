import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SubscriptionsService } from '@core/api/subscriptions/subscriptions.service';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { PageHeader } from '@shared/ui';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import {
  getBillingCycleLabel,
  getDaysUntilExpiryDisplay,
  getPlanDisplay,
  getSubscriptionStatusDisplay,
} from '../subscription.utils';

/**
 * Subscription Payment Page - Always Accessible
 *
 * This page is accessible even when subscription is Inactive — `ApiErrorHandler` redirects here on
 * any 402, which is why it carries no route guard: a role guard would bounce the user to /home and
 * that page's own first request would bounce them straight back.
 *
 * It is instead role-aware from the inside: the subscription detail comes from a TenantAdmin-only
 * endpoint, so anyone else gets the "talk to your administrator" panel rather than a 403 toast.
 */
@Component({
  selector: 'app-subscription-payment',
  imports: [DatePipe, Card, Message, Skeleton, Tag, UsageIndicator, PageHeader],
  templateUrl: './payment.html',
  styleUrl: './payment.css',
})
export class SubscriptionPayment {
  private readonly apiClient = inject(SubscriptionsService);
  private readonly messageHelper = inject(ToastHelper);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  // Bank details for manual payment (manual transfer to company account)
  readonly bankDetails = {
    bankName: 'Ziraat Bankası',
    iban: 'TR00 0000 0000 0000 0000 0000 00',
    accountHolder: 'KuyumSmart A.Ş.',
    recipientDescription: () => {
      const user = this.sessionStore.user();
      const tenantId = user?.tenantId ?? 0;
      return this.t('paymentPage.recipientDesc', { id: tenantId });
    },
  };

  // Payment instructions (localized)
  readonly paymentInstructions = computed(() => [
    this.t('paymentPage.instruction1'),
    this.t('paymentPage.instruction2'),
    this.t('paymentPage.instruction3'),
    this.t('paymentPage.instruction4'),
  ]);

  // Contact information for support
  readonly supportContact = 'destek@kuyumsmart.com';

  /**
   * Whether this user may load the tenant's subscription at all.
   *
   * `GET subscriptions/tenant/{id}` is TenantAdmin/SuperAdmin-only on the backend, and this page is
   * where the 402 handler drops *every* role when a tenant lapses — so for a StoreStaff the request
   * was a guaranteed 403 toast on a page they never asked for. Mirrors `adminGuard`, which is what
   * gates the rest of /admin.
   */
  protected readonly canViewSubscription = this.sessionStore.isTenantAdmin;

  /**
   * Undefined params leave the resource idle and the request unsent — that is the gate. It also
   * covers the tenant-less session (SuperAdmin), which previously sent a literal `0` as the id.
   */
  private readonly subscriptionResource = rxResource({
    params: () => {
      if (!this.canViewSubscription()) return undefined;
      // `?? undefined`, not `?? 0`: a tenant-less session reads null, and only `undefined` leaves
      // the resource idle — `0` used to be sent as a real tenant id.
      return this.sessionStore.user()?.tenantId ?? undefined;
    },
    stream: ({ params: tenantId }) => this.apiClient.getSubscriptionByTenant(tenantId),
  });

  // Computed states
  subscription = computed(() =>
    this.subscriptionResource.hasValue() ? this.subscriptionResource.value() : null,
  );
  loading = computed(() => this.subscriptionResource.isLoading());

  // Display data transformation (matching subscription-view pattern)
  displayData = computed(() => {
    const sub = this.subscription();
    if (!sub) return null;

    const statusDisplay = getSubscriptionStatusDisplay(this.t, sub.currentStatus);
    const planDisplay = getPlanDisplay(this.t, sub.plan);
    const daysUntilExpiryDisplay = getDaysUntilExpiryDisplay(this.t, sub.daysRemaining);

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
      daysUntilExpiryValue: daysUntilExpiryDisplay,
      accessLevel: sub.accessLevel,
      usage: sub.usage,
      paidUntilDate: sub.paidUntilDate,
      currentPeriodEnd: sub.currentPeriod?.periodEnd,
    };
  });

  /**
   * Copy IBAN to clipboard
   */
  copyIban(): void {
    navigator.clipboard.writeText(this.bankDetails.iban).then(
      () => {
        this.messageHelper.success(this.t('paymentPage.ibanCopied'));
      },
      () => {
        this.messageHelper.error(this.t('paymentPage.ibanCopyFailed'));
      },
    );
  }
}
