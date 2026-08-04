import { NgOptimizedImage } from '@angular/common';
import { Component, inject, input } from '@angular/core';
import { injectT, LanguageManager, SupportedLang } from '@core/i18n';
import { DecorativeLine } from '@shared/components/decorative-line/decorative-line';
import { WhatsappButton } from '@shared/components/whatsapp-button/whatsapp-button';
import { ButtonDirective } from 'primeng/button';

/**
 * Reusable authentication card component with decorative styling.
 * Used for login, register, and other auth-related pages.
 */
@Component({
  selector: 'app-auth-card',
  imports: [DecorativeLine, ButtonDirective, WhatsappButton, NgOptimizedImage],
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

  readonly currentLang = this.language.currentLang;

  /** Language options — labels always in native language, never translated. */
  readonly languageOptions: { label: string; value: SupportedLang; flagCode: string }[] = [
    { label: 'Türkçe', value: 'tr-TR', flagCode: 'tr' },
    { label: 'English', value: 'en-US', flagCode: 'us' },
    { label: 'Deutsch', value: 'de-DE', flagCode: 'de' },
  ];

  /** Feature bullet translation keys shown in the left panel on desktop auth pages. */
  readonly panelFeatures = [
    'authPage.panelFeature1',
    'authPage.panelFeature2',
    'authPage.panelFeature3',
    'authPage.panelFeature4',
    'authPage.panelFeature5',
  ];

  switchLanguage(lang: SupportedLang): void {
    if (lang === this.currentLang()) return;
    this.language.setLanguage(lang);
  }
}
