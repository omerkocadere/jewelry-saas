import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import type { NotificationDto, NotificationPayload } from '@core/api/models';
import { LanguageManager } from '@core/i18n';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NotificationManager } from '@core/services/notification-manager';
import { SubscriptionStore } from '@core/state';
import { enUS } from 'date-fns/locale';
import { providePrimeNG } from 'primeng/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { SubscriptionAlert } from '../subscription-alert';
import { NotificationBell } from './notification-bell';

const notice = (
  id: number,
  type: NotificationDto['type'],
  payload: NotificationPayload,
): NotificationDto => ({
  id,
  type,
  referenceId: 31,
  payload,
  isRead: false,
  created: '2026-10-11T09:30:00Z',
});

/** One of each kind the server sends, as its typed payload carries it. */
const TRANSFER = notice(1, 'TransferRequestCreated', {
  kind: 'Transfer',
  sourceStoreId: 1,
  targetStoreId: 2,
  sourceStoreName: 'Avcılar',
  targetStoreName: 'Kadıköy',
  productCount: 3,
  actorName: 'Ayşe Kaya',
});

const VAULT_TRANSFER = notice(2, 'VaultTransferApproved', {
  kind: 'VaultTransfer',
  sourceVaultId: 4,
  targetVaultId: 5,
  sourceVaultName: 'Tezgâh',
  targetVaultName: 'Kasa',
  itemCount: 2,
  actorName: 'Mehmet Demir',
});

const FIS_NOT_INVOICED = notice(3, 'OrderNotInvoiced', {
  kind: 'InvoiceNotIssued',
  orderId: null,
  saleDocumentId: 88,
  number: '2026-0012',
  status: 'Failed',
  errorCode: null,
  reason: null,
});

const ORDER_NOT_INVOICED = notice(4, 'OrderNotInvoiced', {
  kind: 'InvoiceNotIssued',
  orderId: 'ikas-77',
  saleDocumentId: null,
  number: '1045',
  status: 'Failed',
  errorCode: null,
  reason: null,
});

const ORDER_CLOSED = notice(8, 'InvoicedOrderClosed', {
  kind: 'InvoicedOrderClosed',
  orderId: 'ikas-77',
  number: '1045',
  invoiceNumber: 'KGA2026000000001',
  closure: 'Refunded',
});

const RUN_HALTED = notice(5, 'AutoInvoicingHalted', {
  kind: 'AutoInvoicingHalted',
  reason: 'PayFlexAccount',
});

const REVIEW_WAITING = notice(6, 'ComplianceReviewRequested', {
  kind: 'ComplianceReview',
  matchId: 31,
});

const LIST_DOWN = notice(7, 'ComplianceListUnavailable', {
  kind: 'ComplianceListUnavailable',
  lastConfirmedAt: '2026-10-12T08:00:00Z',
});

/** What a row draws, as the template reads it. */
interface Row {
  notification: NotificationDto;
  title: string;
  icon: string;
  detail: string | null;
  actor: string | null;
}

describe('NotificationBell', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function render(notifications: NotificationDto[]) {
    const navigate = vi.fn(() => Promise.resolve(true));
    const markOneRead = vi.fn();

    TestBed.configureTestingModule({
      imports: [NotificationBell],
      providers: [
        providePrimeNG({}),
        // No sentences loaded: a label comes back as its key, with what it was handed left out.
        provideTranslocoTesting(),
        {
          provide: NotificationManager,
          useValue: {
            notifications: signal(notifications),
            unreadCount: signal(notifications.length),
            markOneRead,
          },
        },
        { provide: SubscriptionStore, useValue: { showNotification: signal(false) } },
        { provide: SubscriptionAlert, useValue: {} },
        { provide: LanguageManager, useValue: { currentDateFnsLocale: () => enUS } },
        { provide: Router, useValue: { navigate } },
      ],
    });

    const fixture = TestBed.createComponent(NotificationBell);
    fixture.detectChanges();

    const bell = fixture.componentInstance as unknown as {
      rows(): Row[];
      open(row: Row): void;
    };

    return { bell, navigate, markOneRead };
  }

  it('reads each kind by what its payload carries: the two ends and how much, the sale, the reason', () => {
    const { bell } = render([TRANSFER, VAULT_TRANSFER, FIS_NOT_INVOICED, RUN_HALTED]);

    expect(bell.rows().map(({ detail, actor }) => ({ detail, actor }))).toEqual([
      { detail: 'Avcılar → Kadıköy · notification.itemCount', actor: 'Ayşe Kaya' },
      { detail: 'Tezgâh → Kasa · notification.valuableCount', actor: 'Mehmet Demir' },
      { detail: '#2026-0012', actor: null },
      { detail: 'notification.halt.PayFlexAccount', actor: null },
    ]);
  });

  it('names a counter fiş left without an invoice as a sale, not as an order', () => {
    // One type for both: the run raises OrderNotInvoiced for a fiş's invoice as well as an order's.
    const { bell } = render([FIS_NOT_INVOICED, ORDER_NOT_INVOICED, RUN_HALTED]);

    expect(bell.rows().map((row) => row.title)).toEqual([
      'notification.invoiceNotIssued.sale',
      'notification.OrderNotInvoiced',
      'notification.AutoInvoicingHalted',
    ]);
  });

  it.each([
    [
      'a product transfer on its own list',
      TRANSFER,
      [['/transfers'], { queryParams: { detail: 31 } }],
    ],
    [
      'a kasa transfer on the kasa list, never the product one',
      VAULT_TRANSFER,
      [['/my-vault/transfers'], { queryParams: { detail: 31 } }],
    ],
    [
      'a kasa transfer taken back on the kasa list too',
      { ...VAULT_TRANSFER, type: 'VaultTransferCancelled' as const },
      [['/my-vault/transfers'], { queryParams: { detail: 31 } }],
    ],
    ['a fiş left without an invoice on the fiş itself', FIS_NOT_INVOICED, [['/sales', '88']]],
    [
      'an order left without one in its drawer on the ikas list',
      ORDER_NOT_INVOICED,
      [['/marketplace/ikas'], { queryParams: { order: 'ikas-77' } }],
    ],
    [
      'an invoiced order ikas closed in its drawer on the ikas list',
      ORDER_CLOSED,
      [['/marketplace/ikas'], { queryParams: { order: 'ikas-77' } }],
    ],
    ['a halted run on the invoicing settings', RUN_HALTED, [['/admin/invoicing']]],
    ['a review waiting on that review', REVIEW_WAITING, [['/admin/compliance', '31']]],
    ['a list that could not be updated on the reviews page', LIST_DOWN, [['/admin/compliance']]],
  ])('opens %s, and marks it read', (_, notification, target) => {
    const { bell, navigate, markOneRead } = render([notification]);

    bell.open(bell.rows()[0]);

    expect(markOneRead).toHaveBeenCalledWith(notification.id);
    expect(navigate).toHaveBeenCalledExactlyOnceWith(...target);
  });

  it('says which order ikas closed, and how, in the row — as the İptal / İade list names the kind', () => {
    const { bell } = render([ORDER_CLOSED]);

    expect(bell.rows().map(({ title, icon, detail }) => ({ title, icon, detail }))).toEqual([
      {
        title: 'notification.InvoicedOrderClosed',
        icon: 'pi pi-replay text-accent-warn',
        detail: '#1045 · invoicing.closure.Refunded',
      },
    ]);
  });

  it('says a waiting review and an outage in the words of their own, naming no list and no person', () => {
    const { bell } = render([REVIEW_WAITING, LIST_DOWN]);

    expect(bell.rows().map(({ title, detail, actor }) => ({ title, detail, actor }))).toEqual([
      {
        title: 'notification.ComplianceReviewRequested',
        detail: 'notification.compliance.review',
        actor: null,
      },
      {
        title: 'notification.ComplianceListUnavailable',
        detail: 'notification.compliance.listUnavailable',
        actor: null,
      },
    ]);
  });

  it('draws a kind newer than this bundle as its title alone, and opens nothing for it', () => {
    // The server was updated under a tab left open: the stream now carries a kind this build has no
    // case for. The bell sits in the shell, so a row it cannot read must not be a row that throws.
    const newer = notice(9, 'AutoInvoicingHalted', {
      kind: 'SomethingNewer',
    } as unknown as NotificationPayload);
    const { bell, navigate, markOneRead } = render([newer, TRANSFER]);

    const [unknown, known] = bell.rows();
    expect(unknown).toMatchObject({ detail: null, actor: null });
    expect(known.detail).toBe('Avcılar → Kadıköy · notification.itemCount');

    bell.open(unknown);

    expect(markOneRead).toHaveBeenCalledWith(9);
    expect(navigate).not.toHaveBeenCalled();
  });
});
