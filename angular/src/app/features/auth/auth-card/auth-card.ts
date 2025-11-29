import { Component, input } from '@angular/core';
import { DecorativeLine } from '../../../shared/components/decorative-line/decorative-line';

/**
 * Reusable authentication card component with decorative styling.
 * Used for login, register, and other auth-related pages.
 *
 * @example
 * ```html
 * <app-auth-card
 *   icon="pi-shop"
 *   title="Hesap Oluştur"
 *   subtitle="Kuyumcu mağazanızı kaydederek başlayın"
 * >
 *   <form>...</form>
 * </app-auth-card>
 * ```
 */
@Component({
  selector: 'app-auth-card',
  imports: [DecorativeLine],
  templateUrl: './auth-card.html',
})
export class AuthCard {
  /** PrimeIcons icon name (without 'pi-' prefix), e.g., 'shop', 'sign-in', 'user' */
  readonly icon = input.required<string>();

  /** Main title displayed below the icon */
  readonly title = input.required<string>();

  /** Subtitle/description text */
  readonly subtitle = input<string>();
}
