import { DatePipe } from '@angular/common';
import { Component, computed, inject, viewChild } from '@angular/core';
import { Router, type NavigationExtras } from '@angular/router';
import type { NotificationDto } from '@core/api/models';
import { injectT, LanguageManager, type TranslateFn } from '@core/i18n';
import { NotificationManager } from '@core/services/notification-manager';
import { SubscriptionStore } from '@core/state';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { closureText } from '@shared/invoicing/invoice-labels';
import { SubscriptionAlert } from '../subscription-alert';
// The declarables, not their NgModules: the bell renders inside AppShell, so whatever the modules
// re-export would ride along in the eager bundle unused. Same reasoning as SubscriptionBanner.
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Popover } from 'primeng/popover';
import { Tooltip } from 'primeng/tooltip';

/** The router's arguments for what a notification is about. */
type Target = readonly [commands: string[], extras?: NavigationExtras];

/** What a notification's payload decides about its row: how it reads, and where a tap on it goes. */
interface Reading {
  /**
   * The row's title. Its type's own sentence — except where the type is wider than what happened: the
   * invoice a run could not issue is raised under one type for an online order and a counter fiş alike,
   * and a fiş is named as one rather than read out as an order.
   */
  readonly title: string;
  readonly icon: string;
  /**
   * The line under the title: a transfer's two ends and how much it carries, the order or the fiş
   * left without an invoice, why the automatic run stopped.
   */
  readonly detail: string | null;
  /** Who asked, or who decided — a transfer's. Nobody stands behind an invoicing notice. */
  readonly actor: string | null;
  /** Null when there is nowhere to go: the tap then only marks the row read. */
  readonly target: Target | null;
}

/** A notification with everything its row draws worked out, so the template never computes. */
interface NotificationRow extends Reading {
  readonly notification: NotificationDto;
  readonly relativeTime: string;
}

const TRANSFER_ICON = 'pi pi-arrow-right-arrow-left text-accent-primary';

/**
 * One notification, read by what it carries.
 *
 * <p>The payload says what it is — `kind`, the server's own word — and each kind has its members and
 * no other's, so a line is built from fields the compiler knows are there. It used to arrive as a JSON
 * string, decoded here against a hand-kept interface of every member any kind might have, all optional:
 * the template then read a product transfer's stores off an invoicing notice and found nothing, which
 * happened to be right.</p>
 *
 * <p>A kind added to the contract fails the build at `satisfies never` until it is given a case. One
 * newer than this bundle — the server updated under a tab left open — still arrives on the stream: it
 * is drawn as its title alone and opens nothing, rather than taking the whole bell down with it.</p>
 */
function readingOf({ type, payload, referenceId }: NotificationDto, t: TranslateFn): Reading {
  const title = t(`notification.${type}`);

  switch (payload.kind) {
    case 'Transfer': {
      const count = t('notification.itemCount', { count: payload.productCount });

      return {
        title,
        icon: TRANSFER_ICON,
        detail: `${payload.sourceStoreName} → ${payload.targetStoreName} · ${count}`,
        actor: payload.actorName,
        // The lazy transfers route reads ?detail= and opens its detail dialog — works from any page.
        target: [['/transfers'], { queryParams: { detail: referenceId } }],
      };
    }
    case 'VaultTransfer': {
      const count = t('notification.valuableCount', { count: payload.itemCount });

      return {
        title,
        icon: TRANSFER_ICON,
        detail: `${payload.sourceVaultName} → ${payload.targetVaultName} · ${count}`,
        actor: payload.actorName,
        // Its `referenceId` is a *kasa* transfer's id, so the tap goes to the kasa list — which reads
        // ?detail= the same way — and never to the product screen, where the same number names
        // another record entirely (and a seller is turned away at the door).
        target: [['/my-vault/transfers'], { queryParams: { detail: referenceId } }],
      };
    }
    case 'InvoiceNotIssued':
      return {
        title: payload.saleDocumentId !== null ? t('notification.invoiceNotIssued.sale') : title,
        icon: 'pi pi-file-excel text-accent-error',
        detail: `#${payload.number}`,
        actor: null,
        // A fiş opens on its own screen, where its chip tries the invoice again. An order: the ikas
        // list reads ?order= and opens the order's drawer, where it is retried or set aside.
        target:
          payload.saleDocumentId !== null
            ? [['/sales', String(payload.saleDocumentId)]]
            : [['/marketplace/ikas'], { queryParams: { order: payload.orderId } }],
      };
    case 'InvoicedOrderClosed':
      return {
        title,
        // Something was taken back — the order, all or part of it — and the kind named as the İptal / İade list
        // names it, so the row and the list it leads to read alike.
        icon: 'pi pi-replay text-accent-warn',
        detail: `#${payload.number} · ${closureText(payload.closure, t)}`,
        actor: null,
        // The order's drawer carries the whole warning and the way to clear it.
        target: [['/marketplace/ikas'], { queryParams: { order: payload.orderId } }],
      };
    case 'AutoInvoicingHalted':
      return {
        title,
        icon: 'pi pi-pause-circle text-accent-warn',
        detail: t(`notification.halt.${payload.reason}`),
        actor: null,
        target: [['/admin/invoicing']],
      };
    case 'ComplianceReview':
      return {
        title,
        icon: 'pi pi-shield text-accent-warn',
        detail: t('notification.compliance.review'),
        actor: null,
        target: [['/admin/compliance', String(payload.matchId)]],
      };
    case 'ComplianceListUnavailable':
      return {
        title,
        icon: 'pi pi-exclamation-triangle text-accent-warn',
        detail: t('notification.compliance.listUnavailable'),
        actor: null,
        target: [['/admin/compliance']],
      };
    default:
      // Exhaustiveness check - TypeScript will error if a new kind is added.
      payload satisfies never;
      return {
        title,
        icon: 'pi pi-bell text-muted-color',
        detail: null,
        actor: null,
        target: null,
      };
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
   * The feed, with every row read and every label built once per list change — and once a minute,
   * for the elapsed time — rather than on every change-detection pass of the open popover.
   *
   * The elapsed-time label was a pure pipe, which froze: its input is a fixed timestamp, so Angular
   * never re-ran it and a row rendered at T+0 still read "less than a minute ago" ten minutes later.
   */
  protected readonly rows = computed<NotificationRow[]>(() => {
    this.tick();
    const locale = this.language.currentDateFnsLocale();
    return this.notificationManager.notifications().map((notification) => ({
      notification,
      ...readingOf(notification, this.t),
      relativeTime: formatRelativeTime(notification.created, locale),
    }));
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
  open({ notification, target }: NotificationRow): void {
    this.notificationManager.markOneRead(notification.id);
    this.popover().hide();
    if (target) void this.router.navigate(...target);
  }
}
