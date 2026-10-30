import { inject } from '@angular/core';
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
  tenantRoleGuard,
} from '@core/auth';
import { SessionStore } from '@core/state';
// A type alone: it is erased, so the customers' chunk stays out of this file's.
import type { CardKind } from './features/counterparties/card-kind';
// All guards are CanMatchFn — evaluated before route matching and before lazy bundle download.
//
// The counter's screens sit in one group behind `moduleGuard('Core')`, mirroring the backend, where every
// endpoint group belongs to Core unless it says otherwise: a new counter screen is closed to a plan
// without the counter by being put there, not by someone remembering a guard. A tenant whose plan is only
// the online orders goes to its own start screen instead of into a page of 403s. The screens every plan
// keeps — profile, payment, the online orders, the platform and the account screens under /admin — come
// first, because the group's guard redirects rather than declines: placed before them, it would send a
// Marketplace-only tenant away from its own profile.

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
  // Price screen — a tenant's TV. No login and no shell: it pairs by code and carries its own screen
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
        // The online orders — every tenant role, when the plan includes them; a platform admin only
        // while acting as one of the tenant, since the endpoints answer a tenant's own people. Connecting the
        // store is the owner's alone, and that is the endpoint's policy, not a route's.
        path: 'marketplace',
        canMatch: [tenantRoleGuard, moduleGuard('Marketplace')],
        loadChildren: () =>
          import('./features/marketplace/marketplace.routes').then((m) => m.marketplaceRoutes),
      },
      {
        // Sipariş Takip — a web shop's orders, typed from WhatsApp or read in from ikas. Every tenant role
        // enters and moves orders; the panel's settings are the owner's, and that is the endpoints' policy.
        path: 'order-tracking',
        canMatch: [tenantRoleGuard, moduleGuard('OrderTracking')],
        loadChildren: () =>
          import('./features/order-tracking/order-tracking.routes').then(
            (m) => m.orderTrackingRoutes,
          ),
      },
      // Platform routes - SuperAdmin only
      // canMatch: bundle is never downloaded for non-SuperAdmin users
      {
        path: 'platform',
        canMatch: [superAdminGuard],
        loadChildren: () =>
          import('./features/platform/platform.routes').then((m) => m.platformRoutes),
      },
      // What the tenant invoiced — the owner's. On every plan, ahead of the counter's group like the
      // online orders: `/api/Invoicing` belongs to no module, and the list holds a fiş's invoices and an
      // order's alike. `adminGuard` only keeps a seller from being bounced; the endpoint's policy is the boundary.
      {
        path: 'invoices',
        canMatch: [adminGuard],
        loadComponent: () =>
          import('./features/invoicing/invoice-list/invoice-list').then((m) => m.InvoiceList),
        title: 'invoices',
      },
      // Admin routes - TenantAdmin only
      // canMatch: bundle is never downloaded for non-TenantAdmin users
      {
        path: 'admin',
        canMatch: [adminGuard],
        loadChildren: () => import('./features/admin/admin.routes').then((m) => m.adminRoutes),
      },
      // The counter — Core. Last, so the screens above match before its guard is asked.
      {
        path: '',
        canMatch: [moduleGuard('Core')],
        children: [
          {
            path: 'home',
            loadComponent: () => import('./features/home/home').then((m) => m.Home),
            // One address, two screens — the owner's report of the day, everyone else's shortcuts —
            // so the tab is named as the menu row is: for the screen its reader lands on.
            title: () => (inject(SessionStore).isTenantAdmin() ? 'today' : 'home'),
          },
          {
            path: 'products',
            loadChildren: () =>
              import('./features/products/product.routes').then((m) => m.productRoutes),
          },
          {
            // Widened so a SuperAdmin can reach the library to curate the inspiration gallery. The
            // narrowing moved down to the children: create and the tenant gallery keep
            // canManageStoreGuard, so a SuperAdmin still bounces to /home on those.
            path: 'ai-studio',
            canMatch: [canManageStoreOrSuperAdminGuard],
            loadChildren: () =>
              import('./features/ai-studio/ai-studio.routes').then((m) => m.aiStudioRoutes),
          },
          {
            path: 'inventory',
            canMatch: [canManageStoreGuard],
            loadChildren: () =>
              import('./features/inventory/inventory.routes').then((m) => m.inventoryRoutes),
          },
          {
            // Goods bought by weight from a workshop or a wholesaler. The owner's and the stock
            // officer's, reads included: a purchase says what the tenant paid for its goods, so the
            // endpoints sit behind the same policy and this only keeps a seller from being bounced.
            path: 'stock-purchases',
            canMatch: [canManageStoreGuard],
            loadChildren: () =>
              import('./features/stock-purchases/stock-purchases.routes').then(
                (m) => m.stockPurchasesRoutes,
              ),
          },
          {
            // The suppliers' door onto the card list: wholesalers and workshops, which no screen
            // calls customers. Guarded like the purchases above, and for their reason — a supplier's
            // card is served only to those who may see what the tenant paid, so for a seller this would
            // be a list that is always empty. A card itself, of either kind, opens under `counterparties`.
            path: 'suppliers',
            canMatch: [canManageStoreGuard],
            loadComponent: () =>
              import('./features/counterparties/counterparty-list/counterparty-list').then(
                (m) => m.CounterpartyList,
              ),
            data: { kind: 'supplier' satisfies CardKind },
            title: 'suppliers',
          },
          {
            // The customers' door onto the same list, and no guard: every tenant role sells to customers.
            path: 'customers',
            loadComponent: () =>
              import('./features/counterparties/counterparty-list/counterparty-list').then(
                (m) => m.CounterpartyList,
              ),
            data: { kind: 'customer' satisfies CardKind },
            title: 'customers',
          },
          {
            // What both kinds of card share: the card itself, its statement, the current accounts
            // and the tags. The list is not here — it has the two doors above.
            path: 'counterparties',
            loadChildren: () =>
              import('./features/counterparties/counterparties.routes').then(
                (m) => m.counterpartiesRoutes,
              ),
          },
          {
            // Everything the tenant physically holds — the drawers and the shelves. Its own top-level path
            // rather than a child of `my-vault`, because it is no longer only about the drawers: the
            // shelf is the larger half of the answer in every real tenant.
            //
            // `adminGuard`, and the real boundary is the endpoint's own policy — this only keeps a seller
            // from being bounced by it. "How much does the tenant hold, across its branches" is an owner's
            // question: a seller reads the drawers they work under `/my-vault` and their shelves under
            // `/products`, and needs no total over both. It was open once, on the argument that the screen
            // carried no money; the has total times the gram rate a seller already reads is one
            // multiplication, and stock priced by the piece now carries its cost outright.
            path: 'assets',
            canMatch: [adminGuard],
            loadComponent: () => import('./features/assets/assets').then((m) => m.Assets),
            title: 'holdings',
          },
          {
            // The owner's long views — the sales analysis and the stock report. They were the lower
            // two-thirds of the panel at /home, which now keeps the one question it is opened with.
            // `adminGuard`, as the report endpoints' own policy is: this only keeps a seller from being
            // bounced by it.
            path: 'reports',
            canMatch: [adminGuard],
            loadChildren: () =>
              import('./features/dashboard/report.routes').then((m) => m.reportRoutes),
          },
          {
            // No guard: every tenant role reaches it. Which drawers a seller sees is decided server-side
            // by `Vault.WorkedBy` — their store's kasa plus whatever VaultUser assigns them, a
            // many-to-many that cannot ride in a claim, so no route guard could answer it anyway.
            path: 'my-vault',
            loadChildren: () =>
              import('./features/vaults/vaults.routes').then((m) => m.vaultsRoutes),
          },
          {
            // The bank's own corner — accounts, their ledgers, and the commission sheet. Beside
            // `/my-vault` rather than under it: the model has one Vault and the counter has two words,
            // and this address is the second one. See `banking.routes.ts`.
            path: 'bank',
            canMatch: [adminGuard],
            loadChildren: () =>
              import('./features/banking/banking.routes').then((m) => m.bankingRoutes),
          },
          {
            // Same reasoning as the drawer screens: every tenant role rings up a sale, and which drawer
            // it may move is a server-side question.
            path: 'pos',
            loadChildren: () => import('./features/pos/pos.routes').then((m) => m.posRoutes),
          },
          {
            path: 'sales',
            loadChildren: () => import('./features/pos/pos.routes').then((m) => m.salesRoutes),
          },
          {
            // No role guard: every tenant role reads the prices the tenant's own TVs show the street. The
            // endpoint's policy is the boundary; a platform account with no tenant gets its 403 on the page.
            path: 'live-prices',
            loadComponent: () =>
              import('./features/price-screens/live/live-prices').then((m) => m.LivePrices),
            title: 'livePrices',
          },
          {
            path: 'transfers',
            canMatch: [canManageStoreGuard],
            loadComponent: () =>
              import('./features/transfers/transfer-list/transfer-list').then(
                (m) => m.TransferList,
              ),
            title: 'transfers',
          },
        ],
      },
    ],
  },
  // Catch-all: redirect unknown routes to home
  { path: '**', redirectTo: 'home' },
];
