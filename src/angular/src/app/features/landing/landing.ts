import { NgOptimizedImage } from '@angular/common';
import { Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { WhatsappButton } from '@shared/ui';
import { QRCodeComponent } from 'angularx-qrcode';
import { ButtonDirective } from 'primeng/button';
import { environment } from '@environments/environment';
import { SessionStore } from '@core/state';
import { DEMO_BASE_URL, DEMO_PRODUCTS } from './demo-products';

@Component({
  selector: 'app-landing',
  imports: [QRCodeComponent, ButtonDirective, RouterLink, WhatsappButton, NgOptimizedImage],
  templateUrl: './landing.html',
  styleUrl: './landing.css',
})
export class Landing {
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  /** Self-registration flag — hides the "Try Free" CTA while sign-up is sales-led. */
  protected readonly registrationEnabled = environment.registrationEnabled;

  readonly demoProducts = DEMO_PRODUCTS;

  getProductUrl(shortCode: string): string {
    return `${DEMO_BASE_URL}/product/${shortCode}`;
  }

  handleLoginClick(): void {
    if (this.sessionStore.isAuthenticated()) {
      if (this.sessionStore.isSuperAdmin()) {
        this.router.navigate(['/platform/dashboard']);
      } else {
        this.router.navigate(['/home']);
      }
    } else {
      this.router.navigate(['/login']);
    }
  }
}
