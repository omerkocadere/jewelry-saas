import { Routes } from '@angular/router';
// The guard's own file, never the '@core/auth' barrel — a barrel in a lazy route config hoists its
// whole closure into the initial chunk. See `.claude/rules/frontend.md` → Barrels.
import { canManageStoreGuard } from '@core/auth/can-manage-store.guard';

/**
 * The parent route (app.routes.ts) admits SuperAdmin so they can browse and curate the library.
 * Every other child re-narrows to canManageStoreGuard: those pages end in a render, which is deeply
 * tenant-bound (credits, tenant settings, product upload). The guard returns a UrlTree, so a
 * SuperAdmin landing on one is redirected to /home.
 */
export const aiStudioRoutes: Routes = [
  {
    // `pathMatch: 'full'` is required, not cosmetic: without it this empty path matches as a PREFIX,
    // so its canMatch runs for /ai-studio/library too and the UrlTree cancels that navigation.
    path: '',
    pathMatch: 'full',
    canMatch: [canManageStoreGuard],
    loadComponent: () => import('./ai-studio').then((m) => m.AiStudio),
    title: 'aiStudio',
  },
  {
    // No child guard — the parent's is exactly right. This is the one page both audiences use.
    path: 'library',
    loadComponent: () => import('./library/ai-studio-library').then((m) => m.AiStudioLibrary),
    title: 'aiStudioLibrary',
  },
  {
    path: 'inspirations',
    canMatch: [canManageStoreGuard],
    loadComponent: () =>
      import('./inspirations/ai-studio-inspirations').then((m) => m.AiStudioInspirations),
    title: 'aiStudioInspirations',
  },
];
