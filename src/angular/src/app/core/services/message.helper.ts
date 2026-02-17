import { Injectable, inject } from '@angular/core';
import { PrimeNGMessageSeverity } from '@shared/types/primeng.types';
import { MessageService } from 'primeng/api';

@Injectable({
  providedIn: 'root',
})
export class MessageHelper {
  private readonly messageService = inject(MessageService);

  success(detail: string, summary?: string, life?: number): void {
    this.show('success', summary ?? 'Başarılı', detail, life);
  }

  error(detail: string, summary?: string, life?: number): void {
    this.show('error', summary ?? 'Hata', detail, life);
  }

  info(detail: string, summary?: string, life?: number): void {
    this.show('info', summary ?? 'Bilgi', detail, life);
  }

  warn(detail: string, summary?: string, life?: number): void {
    this.show('warn', summary ?? 'Uyarı', detail, life);
  }

  custom(severity: PrimeNGMessageSeverity, summary: string, detail: string, life?: number): void {
    this.show(severity, summary, detail, life);
  }

  clear(): void {
    this.messageService.clear();
  }

  private show(
    severity: PrimeNGMessageSeverity,
    summary: string,
    detail: string,
    life: number = 5000,
  ): void {
    // Prevent ExpressionChangedAfterItHasBeenCheckedError by deferring to next tick
    // To avoid ExpressionChangedAfterItHasBeenCheckedError,
    // we queue it in the microtask queue (0ms is sufficient).
    setTimeout(() => {
      this.messageService.add({ severity, summary, detail, life });
    }, 0);
  }
}
