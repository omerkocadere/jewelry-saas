import { Routes } from '@angular/router';

/**
 * Platform Module Routes - SuperAdmin only.
 * Guard (superAdminGuard) is applied at the loadChildren boundary in app.routes.ts.
 */
export const platformRoutes: Routes = [
  {
    path: 'dashboard',
    loadComponent: () => import('./dashboard/dashboard').then((m) => m.Dashboard),
    title: 'platformDashboard',
  },
  {
    path: 'tenants',
    loadComponent: () => import('./tenants/tenants').then((m) => m.Tenants),
    title: 'tenants',
  },
  {
    path: 'shortcode-utility',
    loadComponent: () =>
      import('./shortcode-utility/shortcode-utility').then((m) => m.ShortCodeUtility),
    title: 'shortcodeUtility',
  },
  {
    path: 'freeze-list',
    loadComponent: () => import('./freeze-list/freeze-list-page').then((m) => m.FreezeListPage),
    title: 'platformFreezeList',
  },
  {
    path: 'cache',
    loadComponent: () =>
      import('./cache-management/cache-management').then((m) => m.CacheManagement),
    title: 'cacheManagement',
  },
  {
    path: 'users',
    loadComponent: () =>
      import('./users/platform-user-management').then((m) => m.PlatformUserManagement),
    title: 'platformUsers',
  },
  {
    path: 'subscription-plans',
    loadComponent: () =>
      import('./subscription-plans/subscription-plans').then((m) => m.SubscriptionPlans),
    title: 'subscriptionPlans',
  },
  {
    path: 'ai-studio-directions',
    loadComponent: () =>
      import('./ai-studio-directions/ai-studio-directions').then((m) => m.AiStudioDirections),
    title: 'aiStudioDirections',
  },
  {
    path: 'ai-studio-stats',
    loadComponent: () => import('./ai-studio-stats/ai-studio-stats').then((m) => m.AiStudioStats),
    title: 'aiStudioStats',
  },
  {
    // Curation for the tenant-facing gallery. The class is AiStudioInspirationAdmin, distinct from
    // the tenant page's AiStudioInspirations, so the two never get confused at an import site.
    path: 'ai-studio-inspirations',
    loadComponent: () =>
      import('./ai-studio-inspirations/ai-studio-inspiration-admin').then(
        (m) => m.AiStudioInspirationAdmin,
      ),
    title: 'aiStudioInspirationsAdmin',
  },
  { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
];
