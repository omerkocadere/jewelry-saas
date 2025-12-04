import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { QRCodeComponent } from 'angularx-qrcode';
import { Button } from 'primeng/button';

interface DemoProduct {
  shortCode: string;
  label: string;
}

@Component({
  selector: 'app-landing',
  standalone: true,
  imports: [QRCodeComponent, Button, RouterLink],
  templateUrl: './landing.html',
  styleUrl: './landing.css',
})
export class Landing {
  /** Base URL for demo product links */
  private readonly baseUrl = 'https://kuyumsmart.azurewebsites.net';

  /** Demo products to display with QR codes */
  readonly demoProducts: DemoProduct[] = [
    { shortCode: '1', label: 'Ürün 1' },
    { shortCode: '2', label: 'Ürün 2' },
    { shortCode: '3', label: 'Ürün 3' },
    { shortCode: '4', label: 'Ürün 4' },
    { shortCode: '5', label: 'Ürün 5' },
  ];

  /** Generate full URL for a demo product */
  getProductUrl(shortCode: string): string {
    return `${this.baseUrl}/demo?sc=${shortCode}`;
  }
}
