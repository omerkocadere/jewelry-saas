import { Injectable, inject } from '@angular/core';
import { MessageService } from 'primeng/api';
import { PrimeNGMessageSeverity } from '../types/primeng.types';

@Injectable({
  providedIn: 'root',
})
export class MessageHelper {
  private readonly messageService = inject(MessageService);

  // ============ PUBLIC METHODS ============

  success(detail: string, summary?: string, life?: number): void {
    this.show('success', summary ?? 'Success', detail, life);
  }

  error(detail: string, summary?: string, life?: number): void {
    this.show('error', summary ?? 'Error', detail, life);
  }

  info(detail: string, summary?: string, life?: number): void {
    this.show('info', summary ?? 'Information', detail, life);
  }

  warn(detail: string, summary?: string, life?: number): void {
    this.show('warn', summary ?? 'Warning', detail, life);
  }

  /**
   * Show a custom message with specific severity
   */
  custom(severity: PrimeNGMessageSeverity, summary: string, detail: string, life?: number): void {
    this.show(severity, summary, detail, life);
  }

  clear(): void {
    this.messageService.clear();
  }

  // ============ PRIVATE LOGIC ============

  private show(
    severity: PrimeNGMessageSeverity,
    summary: string,
    detail: string,
    life: number = 5000
  ): void {
    // To avoid ExpressionChangedAfterItHasBeenCheckedError,
    // we queue it in the microtask queue (0ms is sufficient).
    setTimeout(() => {
      this.messageService.add({
        severity,
        summary,
        detail,
        life,
      });
    }, 0);
  }
}
