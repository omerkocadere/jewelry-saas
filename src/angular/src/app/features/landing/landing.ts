import { Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { WhatsappButton } from '@shared/components/whatsapp-button/whatsapp-button';
import { QRCodeComponent } from 'angularx-qrcode';
import { Button } from 'primeng/button';
import { environment } from '../../../environments/environment';
import { SessionStore } from '../../core/state';
import { DEMO_BASE_URL, DEMO_PRODUCTS } from '../../shared/constants/demo.constants';

@Component({
  selector: 'app-landing',
  imports: [QRCodeComponent, Button, RouterLink, WhatsappButton],
  templateUrl: './landing.html',
  styleUrl: './landing.css',
})
export class Landing {
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  /** Self-registration flag — hides the "Try Free" CTA while sign-up is sales-led. */
  protected readonly registrationEnabled = environment.registrationEnabled;

  /** Base URL for demo product links */
  private readonly baseUrl = DEMO_BASE_URL;

  /** Demo products to display with QR codes */
  readonly demoProducts = DEMO_PRODUCTS;

  /** Generate full URL for a demo product */
  getProductUrl(shortCode: string): string {
    return `${this.baseUrl}/product/${shortCode}`;
  }

  /**
   * Handle login button click
   * If user is authenticated:
   *   - Admin users → /admin/dashboard
   *   - Regular users → /home
   * If not authenticated → /login
   */
  handleLoginClick(): void {
    if (this.sessionStore.isAuthenticated()) {
      // Check if user has admin role
      if (this.sessionStore.hasRole('SuperAdmin')) {
        this.router.navigate(['/platform/dashboard']);
      } else {
        this.router.navigate(['/home']);
      }
    } else {
      this.router.navigate(['/login']);
    }
  }
}
