import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { SubscriptionsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services';
import { SessionStore } from '@core/state';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { PageHeaderComponent } from '@shared/ui';

import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import {
  getBillingCycleLabel,
  getDaysUntilExpiryDisplay,
  getSubscriptionPlanDisplay,
  getSubscriptionStatusDisplay,
} from '../subscription.utils';

/**
 * Subscription Payment Page - Always Accessible
 *
 * This page is accessible even when subscription is Inactive.
 * Users can view their subscription details and payment information.
 *
 */
@Component({
  selector: 'app-subscription-payment',
  imports: [DatePipe, Card, Message, Skeleton, Tag, Button, UsageIndicator, PageHeaderComponent],
  templateUrl: './payment.html',
  styleUrl: './payment.css',
})
export class SubscriptionPayment {
  private readonly apiClient = inject(SubscriptionsClient);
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
      const tenantId = user?.id ?? 0; // User.Id is the tenant identifier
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

  // rxResource for subscription data (Angular 21 pattern)
  private readonly subscriptionResource = rxResource({
    stream: () => {
      const user = this.sessionStore.user();
      const tenantId = user?.id ?? 0;
      return this.apiClient.getSubscriptionByTenant(tenantId);
    },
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
    const planDisplay = getSubscriptionPlanDisplay(this.t, sub.subscription?.plan);
    const daysUntilExpiryDisplay = getDaysUntilExpiryDisplay(this.t, sub.daysUntilExpiry);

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
        label: getBillingCycleLabel(this.t, sub.subscription?.billingCycle),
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
