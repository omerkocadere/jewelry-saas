import { DatePipe } from '@angular/common';
import { Component, inject, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { NotificationDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { NotificationManager } from '@core/services/notification-manager';
import { ButtonModule } from 'primeng/button';
import { Popover } from 'primeng/popover';
import { TooltipModule } from 'primeng/tooltip';

/** Shape of the (enriched) JSON payload carried by transfer notifications. */
interface TransferNotificationPayload {
  sourceStoreName?: string;
  targetStoreName?: string;
  productCount?: number;
  /** Requester (created) or reviewer (approved/rejected) full name. */
  actorName?: string;
}

@Component({
  selector: 'app-notification-bell',
  imports: [ButtonModule, Popover, TooltipModule, DatePipe],
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  readonly notificationManager = inject(NotificationManager);
  private readonly router = inject(Router);
  protected readonly t = injectT();

  private readonly popover = viewChild.required<Popover>('op');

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

  /** Marks the notification read and opens the related transfer's detail dialog. */
  openTransfer(n: NotificationDto): void {
    this.notificationManager.markOneRead(n.id);
    this.popover().hide();
    // The lazy transfers route reads ?detail= and opens its detail dialog — works from any page.
    void this.router.navigate(['/transfers'], { queryParams: { detail: n.referenceId } });
  }

  /** Parses the notification's JSON payload; returns an empty object for malformed/legacy rows. */
  parsePayload(n: NotificationDto): TransferNotificationPayload {
    try {
      return JSON.parse(n.payload) as TransferNotificationPayload;
    } catch {
      return {};
    }
  }
}
