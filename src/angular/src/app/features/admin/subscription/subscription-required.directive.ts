import { Directive, computed, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { SubscriptionStore } from '@core/state/subscription.store';

/**
 * Disables the host element while the tenant's subscription is read-only or over its action limit,
 * with a tooltip saying which.
 *
 * ```html
 * <button pButton [label]="t('save')" appSubscriptionRequired (click)="save()"></button>
 * <input pInputText appSubscriptionRequired [(ngModel)]="name" />
 * ```
 *
 * <p>Host bindings, not `Renderer2` + `effect()`: toggling an attribute and a couple of classes off
 * a computed boolean is exactly what Angular's own template binding does on every element already —
 * reaching for the imperative DOM API here would only be reimplementing it, less efficiently and
 * with a manual add/removeClass call to keep in sync by hand.</p>
 */
@Directive({
  selector: '[appSubscriptionRequired]',
  host: {
    '[attr.disabled]': 'shouldDisable() ? true : null',
    '[class.opacity-50]': 'shouldDisable()',
    '[class.cursor-not-allowed]': 'shouldDisable()',
    '[class.pointer-events-none]': 'shouldDisable()',
    '[attr.title]': 'shouldDisable() ? disabledReason() : null',
  },
})
export class SubscriptionRequiredDirective {
  private readonly store = inject(SubscriptionStore);
  private readonly t = injectT();

  protected readonly shouldDisable = computed(() => !this.store.canEdit());

  protected readonly disabledReason = computed(() =>
    this.store.isReadOnly()
      ? this.t('subscription.disabledControl.readOnlyReason')
      : this.t('subscription.disabledControl.limitExceededReason'),
  );
}
