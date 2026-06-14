import { Routes } from '@angular/router';

/**
 * AI Studio feature routes (TenantAdmin). The create flow lives at the root; the rendered-variation
 * library at /ai-studio/library.
 */
export const aiStudioRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./ai-studio').then((m) => m.AiStudio),
    title: 'aiStudio',
  },
  {
    path: 'library',
    loadComponent: () => import('./library/ai-studio-library').then((m) => m.AiStudioLibrary),
    title: 'aiStudioLibrary',
  },
];
