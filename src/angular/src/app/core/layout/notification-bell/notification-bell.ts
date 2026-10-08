import { DatePipe } from '@angular/common';
import { Component, computed, inject, viewChild } from '@angular/core';
import { Router, type NavigationExtras } from '@angular/router';
import type { NotificationDto, NotificationType } from '@core/api/models';
import { injectT, LanguageManager, type TranslateFn } from '@core/i18n';
import { NotificationManager } from '@core/services/notification-manager';
import { SubscriptionStore } from '@core/state';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { SubscriptionAlert } from '../subscription-alert';
// The declarables, not their NgModules: the bell renders inside AppShell, so whatever the modules
// re-export would ride along in the eager bundle unused. Same reasoning as SubscriptionBanner.
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Popover } from 'primeng/popover';
import { Tooltip } from 'primeng/tooltip';

/**
 * Shape of the (enriched) JSON payload a notification carries — a product transfer's, a kasa
 * transfer's, or an invoice's that was not issued. Every member optional: a row of another kind
 * simply lacks them.
 */
interface NotificationPayload {
  sourceStoreName?: string;
  targetStoreName?: string;
  productCount?: number;
  /** A kasa transfer's two ends, named — what the row draws under its title. */
  sourceVaultName?: string;
  targetVaultName?: string;
  /** How many valuables the kasa transfer carries. */
  itemCount?: number;
  /** Requester (created) or reviewer (approved/rejected) full name. */
  actorName?: string;
  /** An online order left without an invoice: ikas's id, opened in the order drawer. */
  orderId?: string;
  /** A fiş left without an invoice: its id, opened on the fiş's own screen. */
  saleDocumentId?: number;
  /** What the sale left without an invoice is called by — the order's number, or the fiş's. */
  number?: string;
  /** Why the automatic invoicing run stopped (`AutoIssueHalt`). */
  reason?: string;
}

/** A notification paired with its decoded payload and label, so the template never computes. */
interface NotificationRow {
  notification: NotificationDto;
  payload: NotificationPayload;
  /**
   * The line under the title an invoicing or a kasa-transfer notification adds: the order or the fiş,
   * or why the run stopped, or the two kasas. A product transfer's stores and people are drawn from
   * its payload instead.
   */
  detail: string | null;
  icon: string;
  relativeTime: string;
}

/** How one type of notification reads in the feed, and where a tap on it goes. */
interface NotificationKind {
  readonly icon: string;
  readonly detail?: (payload: NotificationPayload, t: TranslateFn) => string | null;
  /** The router's arguments for what the notification is about. */
  readonly target: (
    notification: NotificationDto,
    payload: NotificationPayload,
  ) => readonly [commands: string[], extras?: NavigationExtras];
}

/** Any of the three product transfer events: no line of its own, and a tap opens the transfer. */
const TRANSFER: NotificationKind = {
  icon: 'pi pi-arrow-right-arrow-left text-accent-primary',
  // The lazy transfers route reads ?detail= and opens its detail dialog — works from any page.
  target: (n) => [['/transfers'], { queryParams: { detail: n.referenceId } }],
};

/**
 * Any of the three kasa transfer events. Its `referenceId` is a *kasa* transfer's id, so the tap goes to
 * the kasa list — which reads ?detail= the same way — and never to the product screen, where the same
 * number names another record entirely (and a seller is turned away at the door).
 */
const VAULT_TRANSFER: NotificationKind = {
  icon: 'pi pi-arrow-right-arrow-left text-accent-primary',
  detail: (payload, t) => {
    if (!payload.sourceVaultName || !payload.targetVaultName) return null;

    const ends = `${payload.sourceVaultName} → ${payload.targetVaultName}`;
    const count = payload.itemCount
      ? t('notification.valuableCount', { count: payload.itemCount })
      : null;

    return count ? `${ends} · ${count}` : ends;
  },
  target: (n) => [['/my-vault/transfers'], { queryParams: { detail: n.referenceId } }],
};

/**
 * Every type the server sends, each with its kind. A `Record`, so a type added to the contract fails the
 * build until it is given one here.
 */
const KINDS: Record<NotificationType, NotificationKind> = {
  TransferRequestCreated: TRANSFER,
  TransferRequestApproved: TRANSFER,
  TransferRequestRejected: TRANSFER,
  VaultTransferCreated: VAULT_TRANSFER,
  VaultTransferApproved: VAULT_TRANSFER,
  VaultTransferRejected: VAULT_TRANSFER,
  OrderNotInvoiced: {
    icon: 'pi pi-file-excel text-accent-error',
    detail: (payload) => (payload.number ? `#${payload.number}` : null),
    // A fiş opens on its own screen, where its chip tries the invoice again. An order: the ikas list reads
    // ?order= and opens the order's drawer, where it is retried or set aside.
    target: (_, payload) =>
      payload.saleDocumentId
        ? [['/sales', String(payload.saleDocumentId)]]
        : [['/marketplace/ikas'], { queryParams: { order: payload.orderId } }],
  },
  AutoInvoicingHalted: {
    icon: 'pi pi-pause-circle text-accent-warn',
    detail: (payload, t) => (payload.reason ? t(`notification.halt.${payload.reason}`) : null),
    target: () => [['/admin/invoicing']],
  },
};

/**
 * A type newer than this bundle — the server updated under a tab left open — reads as a transfer, as
 * every type did before there were others, rather than taking the whole bell down with it.
 */
const kindOf = (type: NotificationType): NotificationKind => KINDS[type] ?? TRANSFER;

/** Decodes one row's JSON payload; an empty object for malformed/legacy rows. */
function parsePayload(notification: NotificationDto): NotificationPayload {
  try {
    return JSON.parse(notification.payload) as NotificationPayload;
  } catch {
    return {};
  }
}

/** Merged notification bell — combines the old separate subscription-status bell and transfer-feed bell
 *  into one icon/popover. The subscription section renders above the transfer list. */
@Component({
  selector: 'app-notification-bell',
  imports: [ButtonDirective, Popover, Tooltip, DatePipe, Message],
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  readonly notificationManager = inject(NotificationManager);
  readonly subscriptionStore = inject(SubscriptionStore);
  /** Severity and copy — shared with SubscriptionBanner so the dot's colour and the banner's cannot
   *  disagree about the same subscription state. */
  readonly alert = inject(SubscriptionAlert);
  private readonly router = inject(Router);
  protected readonly t = injectT();

  private readonly popover = viewChild.required<Popover>('op');

  private readonly language = inject(LanguageManager);
  /** "3 minutes ago" has to keep counting while the popover sits open — see `injectMinuteTick`. */
  private readonly tick = injectMinuteTick();

  /**
   * The feed, with every payload decoded and every label built once per list change.
   *
   * The template used to call the parser from an `@let`, which re-ran `JSON.parse` for every row on
   * every change-detection pass of the open popover — for a string that only changes when the SSE
   * stream pushes a new notification.
   *
   * The elapsed-time label was a pure pipe, which froze: its input is a fixed timestamp, so Angular
   * never re-ran it and a row rendered at T+0 still read "less than a minute ago" ten minutes later.
   */
  protected readonly rows = computed<NotificationRow[]>(() => {
    this.tick();
    const locale = this.language.currentDateFnsLocale();
    return this.notificationManager.notifications().map((notification) => {
      const payload = parsePayload(notification);
      const kind = kindOf(notification.type);
      return {
        notification,
        payload,
        detail: kind.detail?.(payload, this.t) ?? null,
        icon: kind.icon,
        relativeTime: formatRelativeTime(notification.created, locale),
      };
    });
  });

  /**
   * The subscription section renders whenever there is a warning — for every role, not only the one
   * that can pay.
   *
   * It used to be TenantAdmin-only while the banner's *payment button* showed to everyone, i.e.
   * exactly backwards: Suspended makes the whole app read-only and Inactive blocks it outright, for
   * every user on the tenant, so staff were the ones left without an explanation. The action is
   * still admin-only — see SubscriptionAlert.canPay — but the state is not.
   */
  readonly showSubscriptionSection = this.subscriptionStore.showNotification;

  /** Dot shows for unread transfers OR an active subscription warning — must not hide the latter
   *  just because unreadCount() is 0. */
  readonly hasAlert = computed(
    () => this.notificationManager.unreadCount() > 0 || this.showSubscriptionSection(),
  );

  /**
   * Subscription severity outranks the default unread-transfers red when it applies.
   *
   * Design-system accent tokens, not numbered palette stops: each token already carries the right
   * stop per colour scheme, whereas `bg-red-600` stayed the same tone on a dark surface.
   */
  readonly dotColorClass = computed(() => {
    if (!this.showSubscriptionSection()) return 'bg-accent-error';
    switch (this.alert.look().severity) {
      case 'danger':
        return 'bg-accent-error';
      case 'warn':
        return 'bg-accent-warn';
      default:
        return 'bg-accent-info';
    }
  });

  togglePanel(event: Event): void {
    this.popover().toggle(event);
  }

  markAllReadAndHide(): void {
    this.notificationManager.markAllRead();
    this.popover().hide();
  }

  clearAllAndHide(): void {
    this.notificationManager.clearAll();
    this.popover().hide();
  }

  /** Marks the notification read and opens what it is about — a transfer, an order, a fiş, the invoicing settings. */
  open(row: NotificationRow): void {
    const n = row.notification;
    this.notificationManager.markOneRead(n.id);
    this.popover().hide();
    void this.router.navigate(...kindOf(n.type).target(n, row.payload));
  }
}
