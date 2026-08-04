import { NgOptimizedImage } from '@angular/common';
import { Component, inject, input } from '@angular/core';
import { injectT, LanguageManager, LanguageSelect, SupportedLang } from '@core/i18n';
import { DecorativeLine } from '@shared/components/decorative-line/decorative-line';
import { WhatsappButton } from '@shared/components/whatsapp-button/whatsapp-button';

/**
 * Reusable authentication card component with decorative styling.
 * Used for login, register, and other auth-related pages.
 */
@Component({
  selector: 'app-auth-card',
  imports: [DecorativeLine, LanguageSelect, WhatsappButton, NgOptimizedImage],
  templateUrl: './auth-card.html',
})
export class AuthCard {
  /** PrimeIcons icon name (without 'pi-' prefix), e.g., 'shop', 'sign-in', 'user' */
  readonly icon = input.required<string>();

  /** Main title displayed below the icon */
  readonly title = input.required<string>();

  /** Subtitle/description text */
  readonly subtitle = input<string>();

  protected readonly t = injectT();
  private readonly language = inject(LanguageManager);

  /** Feature bullet translation keys shown in the left panel on desktop auth pages. */
  protected readonly panelFeatures = [
    'authPage.panelFeature1',
    'authPage.panelFeature2',
    'authPage.panelFeature3',
    'authPage.panelFeature4',
    'authPage.panelFeature5',
  ];

  protected switchLanguage(lang: SupportedLang): void {
    this.language.setLanguage(lang);
  }
}
