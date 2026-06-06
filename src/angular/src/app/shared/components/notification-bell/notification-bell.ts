import { DatePipe } from '@angular/common';
import { Component, inject, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { NotificationManager } from '@core/services/notification-manager';
import { ButtonModule } from 'primeng/button';
import { OverlayBadge } from 'primeng/overlaybadge';
import { Popover } from 'primeng/popover';

@Component({
  selector: 'app-notification-bell',
  imports: [ButtonModule, OverlayBadge, Popover, RouterLink, DatePipe],
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  readonly notificationManager = inject(NotificationManager);
  protected readonly t = injectT();

  private readonly popover = viewChild.required<Popover>('op');

  togglePanel(event: Event): void {
    this.popover().toggle(event);
  }

  markAllReadAndHide(): void {
    this.notificationManager.markAllRead();
    this.popover().hide();
  }

  markReadAndHide(id: number): void {
    this.notificationManager.markOneRead(id);
    this.popover().hide();
  }
}
