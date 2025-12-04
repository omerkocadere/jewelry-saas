import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { QRCodeComponent } from 'angularx-qrcode';
import { Button } from 'primeng/button';
import { DEMO_BASE_URL, DEMO_PRODUCTS } from '../../shared/constants/demo.constants';

@Component({
  selector: 'app-landing',
  standalone: true,
  imports: [QRCodeComponent, Button, RouterLink],
  templateUrl: './landing.html',
  styleUrl: './landing.css',
})
export class Landing {
  /** Base URL for demo product links */
  private readonly baseUrl = DEMO_BASE_URL;

  /** Demo products to display with QR codes */
  readonly demoProducts = DEMO_PRODUCTS;

  /** Generate full URL for a demo product */
  getProductUrl(shortCode: string): string {
    return `${this.baseUrl}/demo?sc=${shortCode}`;
  }
}
