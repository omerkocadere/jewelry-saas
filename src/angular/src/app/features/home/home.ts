import { Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { AuthService } from '@core/auth/auth.service';
import { SessionStore } from '@core/state';

/**
 * Home page for authenticated users (non-SuperAdmin).
 * This is the landing page after login for store owners.
 */
@Component({
  selector: 'app-home',
  imports: [Button, Card, RouterLink],
  template: `
    <div class="min-h-[calc(100dvh-6rem)] flex items-center justify-center bg-surface-ground p-4">
      <p-card class="w-full max-w-lg">
        <ng-template #header>
          <div class="flex flex-col items-center gap-2 p-6 pb-0">
            <i class="pi pi-shop text-primary text-5xl"></i>
            <h1 class="text-2xl font-semibold text-surface-900">Hoş Geldiniz!</h1>
          </div>
        </ng-template>

        <div class="flex flex-col gap-4 text-center">
          <p class="text-surface-600">
            <strong>{{ sessionStore.user()?.email }}</strong> olarak giriş yaptınız.
          </p>

          <div class="bg-surface-100 rounded-lg p-4">
            <p class="text-surface-500 text-sm">
              Mağaza yönetim paneli yakında aktif olacak. Şu an geliştirme aşamasındayız.
            </p>
          </div>

          <div class="mt-4 flex flex-col gap-2">
            <p-button
              label="Demo Ürünleri Gör"
              icon="pi pi-eye"
              severity="primary"
              routerLink="/demo"
              [queryParams]="{ sc: '1' }"
              styleClass="w-full"
            />
            <p-button
              label="Çıkış Yap"
              icon="pi pi-sign-out"
              severity="secondary"
              [outlined]="true"
              (onClick)="logout()"
              styleClass="w-full"
            />
          </div>
        </div>
      </p-card>
    </div>
  `,
})
export class Home {
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  readonly sessionStore = inject(SessionStore);

  logout(): void {
    this.authService.logout();
    this.router.navigate(['/login']);
  }
}
