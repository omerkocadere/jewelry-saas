import { Directive, ElementRef, Renderer2, computed, effect, inject } from '@angular/core';

import { SubscriptionStore } from '@core/state/subscription.store';

/**
 * Subscription Required Directive
 *
 * Disables form elements and buttons when the user's subscription is in read-only mode
 * or when action limits are exceeded. Uses Angular 21 effect() for reactive DOM updates.
 *
 * Usage:
 * ```html
 * <button pButton label="Kaydet" appSubscriptionRequired (click)="save()"></button>
 * <input pInputText appSubscriptionRequired [(ngModel)]="name" />
 * <p-dropdown appSubscriptionRequired [options]="options" [(ngModel)]="selected" />
 * ```
 *
 * When disabled:
 * - Adds 'disabled' attribute
 * - Adds 'opacity-50' and 'cursor-not-allowed' classes for visual feedback
 * - Adds 'pointer-events-none' to prevent interaction
 * - Shows contextual tooltip explaining why the element is disabled
 */
@Directive({
  selector: '[appSubscriptionRequired]',
  standalone: true,
})
export class SubscriptionRequiredDirective {
  private readonly el = inject(ElementRef);
  private readonly renderer = inject(Renderer2);
  private readonly store = inject(SubscriptionStore);

  // Computed: Disable when user cannot edit (ReadOnly or PaymentOnly access levels)
  private readonly shouldDisable = computed(() => !this.store.canEdit());

  constructor() {
    effect(() => {
      if (this.shouldDisable()) {
        this.disableElement();
      } else {
        this.enableElement();
      }
    });
  }

  private disableElement(): void {
    const nativeElement = this.el.nativeElement;

    // Set disabled attribute for form elements
    this.renderer.setAttribute(nativeElement, 'disabled', 'true');

    // Add visual feedback classes
    this.renderer.addClass(nativeElement, 'opacity-50');
    this.renderer.addClass(nativeElement, 'cursor-not-allowed');
    this.renderer.addClass(nativeElement, 'pointer-events-none');

    // Dynamic tooltip based on subscription state
    const title = this.store.isReadOnly()
      ? 'Aboneliğiniz askıya alındı. Salt okunur moddasınız.'
      : 'İşlem limiti aşıldı. Planınızı yükseltin.';

    this.renderer.setAttribute(nativeElement, 'title', title);
  }

  private enableElement(): void {
    const nativeElement = this.el.nativeElement;

    // Remove disabled attribute
    this.renderer.removeAttribute(nativeElement, 'disabled');

    // Remove visual feedback classes
    this.renderer.removeClass(nativeElement, 'opacity-50');
    this.renderer.removeClass(nativeElement, 'cursor-not-allowed');
    this.renderer.removeClass(nativeElement, 'pointer-events-none');

    // Remove title
    this.renderer.removeAttribute(nativeElement, 'title');
  }
}
