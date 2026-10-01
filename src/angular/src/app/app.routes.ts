import { Routes } from '@angular/router';
import {
  adminGuard,
  authGuard,
  canManageStoreGuard,
  canManageStoreOrSuperAdminGuard,
  guestGuard,
  moduleGuard,
  registrationEnabledGuard,
  superAdminGuard,
} from '@core/auth';
// All guards are CanMatchFn — evaluated before route matching and before lazy bundle download.
//
// `moduleGuard('Core')` on every counter screen mirrors the module gate on its endpoint group: a shop
// whose plan is only the online orders goes to its own start screen instead of into a page of 403s.
// The screens every plan keeps — profile, payment, and the account screens under /admin — carry none.

export const routes: Routes = [
  // Root: redirect to home; authGuard on the shell route handles unauthenticated users
  {
    path: '',
    pathMatch: 'full',
    redirectTo: 'home',
  },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login').then((m) => m.Login),
    canMatch: [guestGuard],
    title: 'login',
  },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
    canMatch: [registrationEnabledGuard, guestGuard],
    title: 'register',
  },
  // Landing page - public marketing page
  {
    path: 'landing',
    loadComponent: () => import('./features/landing/landing').then((m) => m.Landing),
    title: 'landing',
  },
  // Price screen — a shop's TV. No login and no shell: it pairs by code and carries its own screen
  // cookie, so it matches before the authenticated shell below.
  {
    path: 'tv',
    loadComponent: () => import('./features/price-screens/tv/tv-screen').then((m) => m.TvScreen),
    title: 'tv',
  },
  // Product detail - public route (QR code accessible)
  {
    path: 'product/:shortCode',
    loadComponent: () =>
      import('./features/products/product-detail/product-detail').then((m) => m.ProductDetail),
    title: 'productDetail',
  },
  // Short alias route: backend-generated QR codes encode /p/{shortCode}.
  // Redirect to the canonical /product/:shortCode route so printed QR codes continue to work.
  {
    path: 'p/:shortCode',
    redirectTo: 'product/:shortCode',
  },
  // Kiosk mode - full-screen barcode-scan product viewer (no AppShell)
  {
    path: 'kiosk',
    canMatch: [authGuard, moduleGuard('Core')],
    loadComponent: () => import('./features/products/kiosk/kiosk').then((m) => m.Kiosk),
    title: 'kiosk',
  },

  // Authenticated routes (with layout wrapper)
  {
    path: '',
    // Lazy on measurement, not on habit: making the shell eager moves 103 kB into the initial bundle
    // (64.0 → 82.4 kB gzip, +29%) and every anonymous visitor — QR-scan product pages, landing, login
    // — pays it. Preloading still puts the shell in cache before a signed-in user navigates; only a
    // hard refresh straight onto an authenticated URL fetches it inline. That one case is not worth a
    // 29% initial-bundle tax on everyone else.
    loadComponent: () => import('@core/layout/app-shell').then((m) => m.AppShell),
    canMatch: [authGuard],
    children: [
      {
        path: 'home',
        canMatch: [moduleGuard('Core')],
        loadComponent: () => import('./features/home/home').then((m) => m.Home),
        title: 'home',
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/user-profile/user-profile').then((m) => m.UserProfile),
        title: 'profile',
      },
      {
        path: 'payment',
        loadComponent: () =>
          import('./features/admin/subscription/payment/payment').then(
            (m) => m.SubscriptionPayment,
          ),
        title: 'payment',
      },
      {
        path: 'products',
        canMatch: [moduleGuard('Core')],
        loadChildren: () =>
          import('./features/products/product.routes').then((m) => m.productRoutes),
      },
      {
        // Widened so a SuperAdmin can reach the library to curate the inspiration gallery. The
        // narrowing moved down to the children: create and the tenant gallery keep
        // canManageStoreGuard, so a SuperAdmin still bounces to /home on those.
        path: 'ai-studio',
        canMatch: [moduleGuard('Core'), canManageStoreOrSuperAdminGuard],
        loadChildren: () =>
          import('./features/ai-studio/ai-studio.routes').then((m) => m.aiStudioRoutes),
      },
      {
        path: 'inventory',
        canMatch: [moduleGuard('Core'), canManageStoreGuard],
        loadChildren: () =>
          import('./features/inventory/inventory.routes').then((m) => m.inventoryRoutes),
      },
      {
        path: 'customers',
        canMatch: [moduleGuard('Core')],
        loadChildren: () =>
          import('./features/customers/customers.routes').then((m) => m.customersRoutes),
      },
      {
        // Everything the shop physically holds — the drawers and the shelves. Its own top-level path
        // rather than a child of `my-vault`, because it is no longer only about the drawers: the
        // shelf is the larger half of the answer in every real shop.
        //
        // `adminGuard`, and the real boundary is the endpoint's own policy — this only keeps a seller
        // from being bounced by it. "How much does the shop hold, across its branches" is an owner's
        // question: a seller reads the drawers they work under `/my-vault` and their shelves under
        // `/products`, and needs no total over both. It was open once, on the argument that the screen
        // carried no money; the has total times the gram rate a seller already reads is one
        // multiplication, and stock priced by the piece now carries its cost outright.
        path: 'assets',
        canMatch: [moduleGuard('Core'), adminGuard],
        loadComponent: () => import('./features/assets/assets').then((m) => m.Assets),
        title: 'myAssets',
      },
      {
        // No guard: every tenant role reaches it. Which drawers a seller sees is decided server-side
        // by `Vault.WorkedBy` — their store's kasa plus whatever VaultUser assigns them, a
        // many-to-many that cannot ride in a claim, so no route guard could answer it anyway.
        path: 'my-vault',
        canMatch: [moduleGuard('Core')],
        loadChildren: () => import('./features/vaults/vaults.routes').then((m) => m.vaultsRoutes),
      },
      {
        // The bank's own corner — accounts, their ledgers, and the commission sheet. Beside
        // `/my-vault` rather than under it: the model has one Vault and the counter has two words,
        // and this address is the second one. See `banking.routes.ts`.
        path: 'bank',
        canMatch: [moduleGuard('Core'), adminGuard],
        loadChildren: () =>
          import('./features/banking/banking.routes').then((m) => m.bankingRoutes),
      },
      {
        // Same reasoning as the drawer screens: every tenant role rings up a sale, and which drawer
        // it may move is a server-side question.
        path: 'pos',
        canMatch: [moduleGuard('Core')],
        loadChildren: () => import('./features/pos/pos.routes').then((m) => m.posRoutes),
      },
      {
        path: 'sales',
        canMatch: [moduleGuard('Core')],
        loadChildren: () => import('./features/pos/pos.routes').then((m) => m.salesRoutes),
      },
      {
        // No role guard: every tenant role reads the prices the shop's own TVs show the street. The
        // endpoint's policy is the boundary; a platform account with no shop gets its 403 on the page.
        path: 'live-prices',
        canMatch: [moduleGuard('Core')],
        loadComponent: () =>
          import('./features/price-screens/live/live-prices').then((m) => m.LivePrices),
        title: 'livePrices',
      },
      {
        path: 'transfers',
        canMatch: [moduleGuard('Core'), canManageStoreGuard],
        loadComponent: () =>
          import('./features/transfers/transfer-list/transfer-list').then((m) => m.TransferList),
        title: 'transfers',
      },
      {
        // The online orders — every tenant role, when the plan includes them. Connecting the store is
        // the owner's alone, and that is the endpoint's policy, not a route's.
        path: 'marketplace',
        canMatch: [moduleGuard('Marketplace')],
        loadChildren: () =>
          import('./features/marketplace/marketplace.routes').then((m) => m.marketplaceRoutes),
      },
      // Platform routes - SuperAdmin only
      // canMatch: bundle is never downloaded for non-SuperAdmin users
      {
        path: 'platform',
        canMatch: [superAdminGuard],
        loadChildren: () =>
          import('./features/platform/platform.routes').then((m) => m.platformRoutes),
      },
      // Admin routes - TenantAdmin only
      // canMatch: bundle is never downloaded for non-TenantAdmin users
      {
        path: 'admin',
        canMatch: [adminGuard],
        loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
      },
    ],
  },
  // Catch-all: redirect unknown routes to home
  { path: '**', redirectTo: 'home' },
];
