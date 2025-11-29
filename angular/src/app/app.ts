import { Component, inject, signal } from '@angular/core';
import { NavigationStart, Router, RouterOutlet } from '@angular/router';
import { ErrorStore } from './core/ui/error.store';
import { DialogStore } from './core/ui/dialog.store';
import { SessionStore } from './core/auth/session.store';
import { PRIMENG_OVERLAY_IMPORTS } from './shared/modules/primeng-overlay.collection';
import { DialogModule } from 'primeng/dialog';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { ToastModule } from 'primeng/toast';
import { DecorativeLine } from './shared/components/decorative-line/decorative-line';

@Component({
  selector: 'app-root',
  imports: [
    RouterOutlet,

    ButtonModule,
    ToastModule,
    ConfirmDialogModule,
    DialogModule,
    DecorativeLine,
    ...PRIMENG_OVERLAY_IMPORTS,
  ],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  protected readonly title = signal('angular');
  // Authentication check for layout
  readonly session = inject(SessionStore);

  // Global Dialog State
  readonly dialog = inject(DialogStore);

  // Private Injections
  private readonly router = inject(Router);
  private readonly errorStore = inject(ErrorStore);

  constructor() {
    // When the page changes (navigation starts), clear old errors
    this.router.events.subscribe((event) => {
      if (event instanceof NavigationStart) {
        this.errorStore.clearErrors();
        // Optionally, you can also close the dialog:
        // this.dialog.close();
      }
    });
  }
}
