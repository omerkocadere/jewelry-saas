import { Injectable, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { PrimeNGMessageSeverity } from '@shared/types/primeng.types';
import { MessageService } from 'primeng/api';

@Injectable({
  providedIn: 'root',
})
export class ToastHelper {
  readonly #messageService = inject(MessageService);
  readonly #t = injectT();

  success(detail: string, summary?: string, life?: number): void {
    this.show('success', summary ?? this.#t('toast.success'), detail, life);
  }

  error(detail: string, summary?: string, life?: number): void {
    this.show('error', summary ?? this.#t('toast.error'), detail, life);
  }

  info(detail: string, summary?: string, life?: number): void {
    this.show('info', summary ?? this.#t('toast.info'), detail, life);
  }

  warn(detail: string, summary?: string, life?: number): void {
    this.show('warn', summary ?? this.#t('toast.warning'), detail, life);
  }

  /**
   * Convenience method when a custom severity or non-default summary is needed.
   * Param order matches all other helpers: detail first (the required value), summary second (optional override).
   */
  custom(severity: PrimeNGMessageSeverity, detail: string, summary?: string, life?: number): void {
    this.show(severity, summary ?? detail, detail, life);
  }

  clear(): void {
    this.#messageService.clear();
  }

  private show(
    severity: PrimeNGMessageSeverity,
    summary: string,
    detail: string,
    life: number = 5000,
  ): void {
    this.#messageService.add({ severity, summary, detail, life });
  }
}
