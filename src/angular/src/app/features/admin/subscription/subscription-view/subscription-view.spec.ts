import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import type { RecordPaymentCommand, SubscriptionDetailDto, UserProfileDto } from '@core/api/models';
import { SubscriptionPlansService } from '@core/api/subscription-plans/subscription-plans.service';
import { SubscriptionsService } from '@core/api/subscriptions/subscriptions.service';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { AppRoles } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { type Observable, of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CreditWalletStore } from './credit-wallet/credit-wallet.store';
import { SubscriptionView } from './subscription-view';

// jsdom has no `ResizeObserver`, which PrimeNG's tab list asks for as it is drawn, to know when its
// tabs stop fitting. Nothing here is ever resized, so one that never reports is the whole of it.
vi.stubGlobal(
  'ResizeObserver',
  class {
    readonly observe = vi.fn();
    readonly unobserve = vi.fn();
    readonly disconnect = vi.fn();
  },
);

/**
 * A tenant of two people. What it pays is what was agreed with it: last year, 3,000 for the twelve
 * months.
 */
const TENANT = {
  id: 1,
  plan: { planId: 1, planName: 'Basic', enabledModules: ['Core', 'Marketplace'] },
  billingCycle: 'Monthly',
  seatCount: 2,
  periods: [
    {
      periodStart: '2025-10-09',
      periodEnd: '2026-10-08',
      amount: 3_000,
      planIdSnapshot: 1,
      enabledModulesSnapshot: ['Core', 'Marketplace'],
      seatCountSnapshot: 2,
      isTrial: false,
    },
  ],
  payments: [],
  currentStatus: 'Active',
  accessLevel: 'Full',
  nextPeriodStartDate: '2026-10-09',
  isNextPeriodFreshStart: false,
  usage: {
    userCount: 2,
    productCount: 0,
    storeCount: 1,
    limits: { seatCount: 2, productLimit: null },
  },
  cancelAtPeriodEnd: false,
  isVip: false,
} as unknown as SubscriptionDetailDto;

type PaymentForm = FieldTree<{
  amount: number | null;
  isSupplementary: boolean;
  periodCount: number | null;
  notes: string;
}>;

async function render() {
  const recordPayment = vi.fn<(command: RecordPaymentCommand) => Observable<number>>(() => of(1));

  await TestBed.configureTestingModule({
    imports: [SubscriptionView],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: SubscriptionsService,
        useValue: {
          getSubscriptionByTenant: () => of({ ...TENANT }),
          recordPayment,
        } as unknown as SubscriptionsService,
      },
      {
        provide: SubscriptionPlansService,
        useValue: {
          // The catalog the plan picker offers: the counter with the online orders, and the online orders alone.
          getAll: () =>
            of([
              { id: 1, name: 'Basic', enabledModules: ['Core', 'Marketplace'], isActive: true },
              { id: 2, name: 'Pazaryeri', enabledModules: ['Marketplace'], isActive: true },
            ]),
        } as unknown as SubscriptionPlansService,
      },
      { provide: TenantsService, useValue: {} },
      { provide: ToastHelper, useValue: { success: vi.fn(), error: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: vi.fn() } },
    ],
  })
    // No wallet: the AI+ tab and its balance card are another screen's, with requests of their own.
    .overrideComponent(SubscriptionView, {
      set: {
        providers: [
          {
            provide: CreditWalletStore,
            useValue: { available: () => false, connectTenant: () => undefined },
          },
        ],
      },
    })
    .compileComponents();

  // The platform's own account: the one that records payments, on whichever tenant it opened.
  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'platform@example.com',
    firstName: 'A',
    lastName: 'B',
    roles: [AppRoles.SuperAdmin],
    enabledModules: [],
  } as unknown as UserProfileDto);

  const fixture = TestBed.createComponent(SubscriptionView);
  fixture.componentRef.setInput('tenantId', 7);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const page = fixture.componentInstance as unknown as {
    paymentForm: PaymentForm;
    planOptions(): { label: string; description: string }[];
    reloadSubscription(): void;
  };
  const el = fixture.nativeElement as HTMLElement;
  const save = async (): Promise<void> => {
    el.querySelector('#periodCount')!
      .closest('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
  };
  /** The platform opens another tenant in the same dialog. */
  const openTenant = async (tenantId: number): Promise<void> => {
    fixture.componentRef.setInput('tenantId', tenantId);
    await settle();
  };

  return { page, el, recordPayment, settle, save, openTenant };
}

/**
 * Every tenant is on a price of its own. What a period costs is what the admin types as it is opened, and
 * that is what is recorded — a plan carries no price, and nothing is figured from seats.
 */
describe('SubscriptionView — recording a payment', () => {
  it('records the amount the admin types for the months', async () => {
    const { page, recordPayment, save } = await render();

    page.paymentForm.amount().value.set(3_000);
    page.paymentForm.periodCount().value.set(12);
    await save();

    expect(recordPayment).toHaveBeenCalledOnce();
    expect(recordPayment.mock.calls[0][0]).toMatchObject({
      tenantId: 7,
      amount: 3_000,
      periodCount: 12,
      isSupplementary: false,
    });
  });

  /**
   * A box that arrives already filled is saved by habit, and a period opened at a figure nobody agreed
   * is a payment record that is wrong. It arrives empty, and an empty box opens nothing.
   */
  it('starts with no amount, and opens no period until one is typed', async () => {
    const { page, recordPayment, save } = await render();

    expect(page.paymentForm.amount().value()).toBeNull();
    await save();

    expect(recordPayment).not.toHaveBeenCalled();
  });

  it('opens the months of a tenant that pays nothing, at the 0 that was typed', async () => {
    const { page, recordPayment, save } = await render();

    page.paymentForm.amount().value.set(0);
    page.paymentForm.periodCount().value.set(12);
    await save();

    expect(recordPayment).toHaveBeenCalledOnce();
    expect(recordPayment.mock.calls[0][0]).toMatchObject({ amount: 0, periodCount: 12 });
  });

  it('takes no less than 1 for a supplementary payment: nothing added is not a payment', async () => {
    const { page, recordPayment, settle, save } = await render();

    page.paymentForm.isSupplementary().value.set(true);
    await settle();

    page.paymentForm.amount().value.set(0);
    await save();
    expect(recordPayment).not.toHaveBeenCalled();

    page.paymentForm.amount().value.set(40);
    await save();
    expect(recordPayment).toHaveBeenCalledOnce();
    expect(recordPayment.mock.calls[0][0]).toMatchObject({ amount: 40, isSupplementary: true });
  });

  /**
   * The dialog stays mounted between tenants. A figure typed for one and not saved must not be waiting,
   * typed, in the form of the next.
   */
  it('shows the next tenant a blank form, not what was typed for the last one', async () => {
    const { page, openTenant } = await render();

    page.paymentForm.amount().value.set(3_000);
    page.paymentForm.notes().value.set('yıllık anlaşma');
    await openTenant(8);

    expect(page.paymentForm.amount().value()).toBeNull();
    expect(page.paymentForm.notes().value()).toBe('');
  });

  /**
   * A reload of the same tenant is not a new opening. Every refetch hands back a fresh subscription, and
   * a form seeded from it would go blank under the admin each time something else on the screen saved.
   */
  it('keeps what was typed through a reload of the same tenant', async () => {
    const { page, settle } = await render();

    page.paymentForm.amount().value.set(3_000);
    page.paymentForm.notes().value.set('yıllık anlaşma');
    page.reloadSubscription();
    await settle();

    expect(page.paymentForm.amount().value()).toBe(3_000);
    expect(page.paymentForm.notes().value()).toBe('yıllık anlaşma');
  });

  it('draws nothing figured from seats: no seat arithmetic, no monthly total, no discount', async () => {
    const { el } = await render();

    for (const key of [
      'subscriptionView.previewSeatBreakdown',
      'subscriptionView.previewDiscountLabel',
      'subscriptionView.previewNetLabel',
      'subscriptionView.monthlyTotalLabel',
      'subscriptionView.monthlyDiscountLabel',
      'subscriptionView.periodBreakdown',
    ]) {
      expect(el.textContent).not.toContain(key);
    }
  });

  it('tells the plans apart by what they open, where a plan is picked', async () => {
    const { page } = await render();

    expect(page.planOptions().map((option) => [option.label, option.description])).toEqual([
      ['Basic', 'plans.module.Core + plans.module.Marketplace'],
      ['Pazaryeri', 'plans.module.Marketplace'],
    ]);
  });
});
