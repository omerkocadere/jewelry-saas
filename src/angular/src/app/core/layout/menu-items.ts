import { TENANT_MODULES, type TenantModule } from '@core/constants';
import type { TranslateFn } from '@core/i18n';
import { SessionStore, SubscriptionStore } from '@core/state';

/**
 * Why a row is in the menu but cannot be opened.
 *
 * Today only `module`: a screen of a module this tenant's plan does not include. Carried as the reason rather than as a
 * pre-rendered badge or tooltip string, so the *presentation* of "unavailable" — dimming, the lock
 * glyph, the explanation, where each of those survives on a 3rem rail — is decided once in
 * `SidebarNav` and not spread across this factory.
 */
export type NavUnavailable = 'module';

/**
 * A navigation entry — one row of the sidebar, and the source of the home screen's quick-access
 * tiles.
 *
 * Deliberately **not** an extension of PrimeNG's `MenuItem`. Nothing here is ever handed to a
 * PrimeNG component as a model: the Sidebar is a compound API built from explicit markup, so
 * inheriting `MenuItem` bought no binding and imported twenty fields this app has no answer for
 * (`command`, `target`, `expanded`, `queryParams`, …) plus a `routerLink` typed `any`, which is
 * exactly the field every consumer needs narrowed.
 */
export interface NavItem {
  /**
   * Stable identity, unique across the whole tree.
   *
   * Not derived from the label: `nav.aiStudio` is emitted twice for a user holding both SuperAdmin
   * and TenantAdmin — once as a tenant leaf, once as the platform group — and tracking a `@for` on
   * the label makes that pair collide (NG0955, rows dropped or mis-associated). Not derived from
   * `routerLink` either, since a group and an unbuilt feature have none.
   */
  readonly id: string;
  readonly label: string;
  readonly icon: string;
  /** Absent on a group header and on a feature that is not built yet — both are inert rows. */
  readonly routerLink?: string;
  /** Sub-label for the home screen's tiles. Never rendered in the sidebar. */
  readonly description?: string;
  /** Set when the row must render inert; absent means the row is a working link. */
  readonly unavailable?: NavUnavailable;
  readonly children?: readonly NavItem[];
}

/**
 * A row as the factory writes it: a {@link NavItem} and the plan module it belongs to — the counter,
 * `Core`, unless the row or its group says otherwise, and `null` for what every plan keeps. The same
 * default the backend gives an endpoint group, so a new counter row is kept off a plan without the
 * counter by being written, not by someone remembering to hide it. Read only here: what leaves the
 * factory is a `NavItem`, locked or not.
 */
interface NavRow extends Omit<NavItem, 'unavailable' | 'children'> {
  readonly module?: TenantModule | null;
  readonly children?: readonly NavRow[];
}

/**
 * What the plan does to each row. A row without a module of its own takes its group's.
 *
 * With `showLocked` — the plan holds the counter, `Core`, which is everything — each leaf the plan
 * lacks the module of is locked and kept, so the tenant sees what it could add. Without it, a plan that
 * is only one of the smaller modules sees its own rows and nothing else: a locked row it can never
 * open is dropped, not drawn.
 *
 * A heading whose every row is locked is locked with them, and drawn as that one row: a heading that
 * kept its chevron over four locked rows read as something to open, and opened on nothing. A heading
 * with one row that still opens stays a heading, its locked rows beside the open one. A heading left
 * with no row at all is dropped. Without the counter, where nothing is locked, a heading that is no module's (Yönetim)
 * left with one row gives way to it too.
 *
 * With `alone` — the plan is one smaller module and nothing else — a module's heading gives way to its
 * rows: the menu is that module, so a heading over them names what the tenant already knows and costs a
 * tap to open. Two modules without the counter keep their headings — there the heading is what tells
 * them apart — and Yönetim, the account screens' heading rather than a module's, stays.
 */
function applyPlan(
  rows: readonly NavRow[],
  session: SessionStore,
  showLocked: boolean,
  alone: boolean,
  inherited: TenantModule | null = 'Core',
): NavItem[] {
  return rows.flatMap(({ module, children, ...item }): NavItem[] => {
    const own = module === undefined ? inherited : module;
    if (!children) {
      if (!own || session.canUseModule(own)) return [item];
      return showLocked ? [{ ...item, unavailable: 'module' }] : [];
    }

    const under = applyPlan(children, session, showLocked, alone, own);
    if (under.length === 0) return [];
    if (alone && module) return under;
    // Without the counter nothing is locked, and a heading that is no module's — Yönetim — can be left with one row: it
    // is drawn as that row, since a heading over one row only costs a tap to open (owner, 2026-11-05).
    if (!showLocked && !module && under.length === 1 && !under[0]?.children) return under;
    return under.every((row) => row.unavailable)
      ? [{ ...item, unavailable: 'module' }]
      : [{ ...item, children: under }];
  });
}

/**
 * One block of the sidebar, drawn as its own `p-sidebar-group` with a divider above the next.
 *
 * A list of lists rather than a `separator` row inside one list: PrimeNG's Sidebar has no separator
 * part — its sections *are* groups — so a flag on a row would be a fake item every consumer has to
 * skip, and the home screen's tiles would have to know to drop it.
 */
export type NavSection = readonly NavItem[];

/**
 * Rows that exist only for some readers, spread into the list where they stand. The rows are built either
 * way — a few `t()` lookups — which is what keeps every such row one line of decision, not a branch.
 */
function rowsIf(shown: boolean, rows: NavRow[]): NavRow[] {
  return shown ? rows : [];
}

/**
 * Menu factory — the whole navigation tree, in sections.
 *
 * @param session      who is looking: the role decides which rows exist, the plan which of them open
 * @param subscription plan state; PaymentOnly users get no menu at all
 * @param t            translation function from `injectT()`
 *
 * Notification counts are deliberately absent: they are hung on rows by `SidebarNav`, keyed on
 * `routerLink`, so this factory names no individual feature's counter and the home screen never
 * sees one. Add a new source in `AppShell.menuBadges`, never here.
 *
 * PaymentOnly users get an empty menu: the interceptor should already have them at
 * /subscription/payment, and this is the defensive half of that.
 */
export function getMenuItems(
  session: SessionStore,
  subscription: SubscriptionStore,
  t: TranslateFn,
): NavSection[] {
  if (subscription.isPaymentOnly()) return [];

  // Every row below is the counter's — `Core` — unless it says otherwise: the account screens under
  // Yönetim (users, subscription, invoicing settings), which every plan keeps, the online orders, and the platform.
  // The stores are the counter's: a branch holds stock and a kasa, so the row is locked on the online orders' plan.
  // A plan with the counter draws the rows of the module it lacks, locked: the tenant sees what the other plan
  // adds. A plan without the counter draws only its own rows.
  const showLocked = session.canUseModule('Core');
  // The counter and the online orders invoice; the order panel alone does not (owner, 2026-11-05), so a plan that is that
  // module alone has neither the list of invoices nor the settings that make them — and, by the owner's word, no
  // subscription screen: its Yönetim holds the users alone, drawn as that one row.
  const invoices = session.canUseModule('Core') || session.canUseModule('Marketplace');
  const orderPanelAlone = !invoices && session.canUseModule('OrderTracking');

  // A plan that is one smaller module and nothing else draws that module's rows with no heading over them.
  const alone = !showLocked && TENANT_MODULES.filter((m) => session.canUseModule(m)).length === 1;

  // One address, two screens: `/home` is the owner's report of the day and everyone else's row of
  // shortcuts (`Home` branches on role), so the row is named for the screen its reader lands on.
  const home: NavRow = {
    id: 'home',
    label: session.isTenantAdmin() ? t('nav.today') : t('nav.home'),
    icon: 'pi pi-home',
    routerLink: '/home',
  };

  // The day's prices, in a section of their own under the counter rather than among the products: a
  // screen to look at, not a step of the sale. Every role reaches it — the live board is what the
  // tenant's TVs show the street, so nothing on it is withheld from a seller.
  const livePrices: NavRow = {
    id: 'live-prices',
    label: t('nav.livePrices'),
    icon: 'pi pi-wave-pulse',
    description: t('nav.desc.livePrices'),
    routerLink: '/live-prices',
  };

  // The online orders, under the prices: a second till the tenant works from the same phone. Every
  // tenant role takes the orders it is sent — only connecting the ikas store is the owner's, and
  // that is decided on the page. Not a platform admin's: they have no tenant to connect.
  const marketplace: NavRow[] = session.hasTenantRole()
    ? [
        {
          id: 'marketplace-group',
          label: t('nav.marketplaceGroup'),
          icon: 'pi pi-shopping-bag',
          module: 'Marketplace',
          children: [
            {
              id: 'marketplace-ikas',
              label: t('nav.ikas'),
              icon: 'pi pi-shopping-bag',
              description: t('nav.desc.ikas'),
              routerLink: '/marketplace/ikas',
            },
          ],
        },
      ]
    : [];

  // Sipariş Takip — a web shop's every order in one list, typed from WhatsApp or read in from ikas. Every
  // tenant role enters and moves orders; the catalogue and the panel's settings are the owner's.
  const orderTracking: NavRow[] = session.hasTenantRole()
    ? [
        {
          id: 'order-tracking-group',
          label: t('nav.orderTrackingGroup'),
          icon: 'pi pi-list-check',
          module: 'OrderTracking',
          children: [
            {
              id: 'order-tracking-orders',
              label: t('nav.orderTrackingOrders'),
              icon: 'pi pi-list-check',
              description: t('nav.desc.orderTrackingOrders'),
              routerLink: '/order-tracking',
            },
            {
              id: 'order-tracking-new',
              label: t('nav.orderTrackingNew'),
              icon: 'pi pi-plus',
              description: t('nav.desc.orderTrackingNew'),
              routerLink: '/order-tracking/new',
            },
            {
              id: 'order-tracking-customers',
              label: t('nav.orderTrackingCustomers'),
              icon: 'pi pi-users',
              description: t('nav.desc.orderTrackingCustomers'),
              routerLink: '/order-tracking/customers',
            },
            // DHL's parcels, while the owner's "DHL Excel'i" switch is on: the page's endpoints refuse otherwise.
            // Every tenant role — they are staff endpoints. Right above the settings (owner, 2026-11-05), so the
            // row sits last for the roles that have none.
            ...rowsIf(session.dhlExportOn(), [
              {
                id: 'order-tracking-parcels',
                label: t('nav.orderTrackingParcels'),
                icon: 'pi pi-truck',
                description: t('nav.desc.orderTrackingParcels'),
                routerLink: '/order-tracking/parcels',
              },
            ]),
            ...rowsIf(session.isTenantAdmin(), [
              {
                id: 'order-tracking-settings',
                label: t('nav.orderTrackingSettings'),
                icon: 'pi pi-cog',
                description: t('nav.desc.orderTrackingSettings'),
                routerLink: '/order-tracking/settings',
              },
            ]),
          ],
        },
      ]
    : [];

  // The counter, in the order it is worked: find the piece, show it to the customer. Every role reaches
  // those two; only the plan can lock them. Ringing it up, Yeni Satış, leads the block below, where the
  // sale's paperwork starts.
  //
  // Under them, for whoever manages the store, the two jobs done on the same shelves every day: moving
  // pieces between stores and counting them. They sit with the counter rather than further down because
  // they are reached as often as the sale is.
  const counter: NavRow[] = [
    {
      id: 'products',
      label: t('nav.products'),
      icon: 'pi pi-tag',
      description: t('nav.desc.products'),
      routerLink: '/products',
    },
    {
      id: 'kiosk',
      label: t('nav.kiosk'),
      icon: 'pi pi-qrcode',
      description: t('nav.desc.kiosk'),
      routerLink: '/kiosk',
    },
    ...rowsIf(session.canManageStore(), [
      {
        id: 'transfers',
        label: t('nav.transfers'),
        icon: 'pi pi-arrow-right-arrow-left',
        description: t('nav.desc.transfers'),
        routerLink: '/transfers',
      },
      {
        id: 'inventory',
        label: t('nav.inventory'),
        icon: 'pi pi-wifi',
        description: t('nav.desc.inventory'),
        routerLink: '/inventory',
      },
    ]),
  ];

  // What the day took AND what it earned, on one row, because they are one question asked twice
  // over the same documents. They used to be two: the takings any role could reach, and a profit
  // report that shipped with no menu entry at all and so was never opened once.
  const daySummary: NavRow = {
    id: 'day-summary',
    label: t('nav.daySummary'),
    icon: 'pi pi-chart-bar',
    description: t('nav.desc.daySummary'),
    routerLink: '/sales/summary',
  };

  // The owner's long views. Admin only, matching their endpoints: drawn for a seller they would be
  // rows that bounce them, and a menu that lists what an account cannot open is a menu it stops
  // reading.
  const ownerReports: NavRow[] = [
    {
      id: 'sales-analysis',
      label: t('nav.salesAnalysis'),
      icon: 'pi pi-chart-line',
      description: t('nav.desc.salesAnalysis'),
      routerLink: '/reports/sales',
    },
    {
      id: 'stock-report',
      label: t('nav.stockReport'),
      icon: 'pi pi-box',
      description: t('nav.desc.stockReport'),
      routerLink: '/reports/stock',
    },
  ];

  const items: NavRow[] = [
    // Ringing a piece up, at the head of what follows it: the sale, then the invoices it leads to, then
    // the fişler. Every role reaches it; only the plan can lock it.
    {
      id: 'pos',
      label: t('nav.pos'),
      icon: 'pi pi-shopping-cart',
      description: t('nav.desc.pos'),
      routerLink: '/pos',
    },
    // The owner's list of what the tenant invoiced: its endpoint is the owner's alone — a stock officer
    // issues an invoice from the fiş and reads nothing across the whole tenant — so the row is too.
    ...rowsIf(session.isTenantAdmin() && invoices, [
      {
        id: 'invoices',
        label: t('nav.invoices'),
        icon: 'pi pi-file-edit',
        description: t('nav.desc.invoices'),
        routerLink: '/invoices',
        module: null,
      },
    ]),
    // Near Ürünler rather than under Kasa: it counts the shelves as well as the drawers, and a
    // screen answering "mağazada kaç gram altınım var" filed under a drawer heading reads as though
    // it were only about the çekmece.
    //
    // Admin only, matching the endpoint. Drawn for a seller it would be a row that bounces them, and
    // a menu that lists what an account cannot open is a menu it stops reading.
    ...rowsIf(session.isTenantAdmin(), [
      {
        id: 'holdings',
        label: t('nav.holdings'),
        icon: 'pi pi-wallet',
        description: t('nav.desc.holdings'),
        routerLink: '/assets',
      },
    ]),
    // A look back at what the counter rang up, and the ledgers it feeds.
    {
      id: 'sales',
      label: t('nav.sales'),
      icon: 'pi pi-receipt',
      description: t('nav.desc.sales'),
      routerLink: '/sales',
    },
    // Goods bought by weight from a workshop or a wholesaler, under the fişler: what the tenant sold,
    // then what it bought. Reached far less often than the rows above it, so it no longer heads a
    // block. TenantAdmin and StockOfficer only, and for a reason of its own: a purchase says what the
    // tenant paid, which is withheld from the counter everywhere else.
    ...rowsIf(session.canManageStore(), [
      {
        id: 'stock-purchases',
        label: t('nav.stockPurchases'),
        icon: 'pi pi-truck',
        description: t('nav.desc.stockPurchases'),
        routerLink: '/stock-purchases',
      },
    ]),
    // The reports, under one heading for the account that has more than one of them. The owner's
    // panel at /home is the short form of all three; these are where each is read in full.
    //
    // A seller has only the first, and gets it as a row rather than as a group of one: a heading to
    // open, to find a single screen under it, is a tap that buys nothing at closing time.
    ...(session.isTenantAdmin()
      ? [
          {
            id: 'reports-group',
            label: t('nav.reportsGroup'),
            icon: 'pi pi-chart-bar',
            children: [daySummary, ...ownerReports],
          },
        ]
      : [daySummary]),
    // The cards and their accounts under one heading. Grouping is not cosmetic here: this list ran
    // to fourteen top-level rows, which on a phone is a sidebar nobody reaches the bottom of.
    //
    // A wholesaler or a workshop is not a customer, so the suppliers have a row of their own and the
    // heading over both is the word that holds both. A seller is served no supplier's card anywhere:
    // their group holds customers alone, and keeps the customers' name.
    {
      id: 'counterparties-group',
      label: t(session.canManageStore() ? 'nav.cardsGroup' : 'nav.customersGroup'),
      icon: 'pi pi-users',
      children: [
        {
          id: 'customers',
          label: t('nav.customers'),
          icon: 'pi pi-users',
          description: t('nav.desc.customers'),
          routerLink: '/customers',
        },
        ...rowsIf(session.canManageStore(), [
          {
            id: 'suppliers',
            label: t('nav.suppliers'),
            icon: 'pi pi-building',
            description: t('nav.desc.suppliers'),
            routerLink: '/suppliers',
          },
        ]),
        {
          id: 'counterparty-balances',
          label: t('nav.currentAccounts'),
          icon: 'pi pi-wallet',
          description: t('nav.desc.currentAccounts'),
          routerLink: '/counterparties/balances',
        },
        {
          id: 'counterparty-tags',
          label: t('nav.counterpartyTags'),
          icon: 'pi pi-tags',
          description: t('nav.desc.counterpartyTags'),
          routerLink: '/counterparties/tags',
        },
      ],
    },
    {
      id: 'vault-group',
      label: t('nav.vaultGroup'),
      icon: 'pi pi-inbox',
      children: [
        {
          id: 'my-vault',
          label: t('nav.myVaults'),
          icon: 'pi pi-inbox',
          description: t('nav.desc.myVaults'),
          routerLink: '/my-vault',
        },
        {
          // Every kasa's history in one list — the way in for an owner who asks "what happened today".
          id: 'vault-movements',
          label: t('nav.vaultMovements'),
          icon: 'pi pi-list',
          description: t('nav.desc.vaultMovements'),
          routerLink: '/my-vault/all',
        },
        {
          id: 'vault-transfers',
          label: t('nav.vaultTransfers'),
          icon: 'pi pi-arrows-h',
          description: t('nav.desc.vaultTransfers'),
          routerLink: '/my-vault/transfers',
        },
        {
          id: 'vault-counts',
          label: t('nav.vaultCounts'),
          icon: 'pi pi-check-square',
          description: t('nav.desc.vaultCounts'),
          routerLink: '/my-vault/counts',
        },
      ],
    },
  ];

  // The bank, beside the drawers and not inside them. A bank account is a Vault in the model —
  // a lira at the bank and a lira in the çekmece are one holding, on one ledger — and it is not a
  // kasa at the counter, which is the word this group exists to keep separate. Admin-only by the
  // same predicate as its route's `adminGuard`, or the group would show a seller links that bounce
  // them to /home.
  if (session.isTenantAdmin()) {
    items.push({
      id: 'banking',
      label: t('nav.bankingGroup'),
      icon: 'pi pi-building-columns',
      children: [
        {
          id: 'bank-accounts',
          label: t('nav.bankAccounts'),
          icon: 'pi pi-building-columns',
          description: t('nav.desc.bankAccounts'),
          routerLink: '/bank/accounts',
        },
        {
          id: 'bank-card-commissions',
          label: t('nav.cardCommissions'),
          icon: 'pi pi-credit-card',
          description: t('nav.desc.cardCommissions'),
          routerLink: '/bank/card-commissions',
        },
      ],
    });
  }

  // The owner's review of customer cards the screening held, a row of its own above Yönetim: it is something to
  // answer while a customer waits at the counter, not a setting. One screen, so a row and not a group — a heading
  // to open for a single screen is a tap that buys nothing. Owner only, like the route and the endpoints. Not for a tenant
  // the platform turned MASAK off for: nothing is screened there, and a review left open from before holds no card — it
  // waits, untouched, for MASAK to be turned back on.
  if (session.isTenantAdmin() && session.complianceEnabled()) {
    items.push({
      id: 'compliance',
      label: t('nav.compliance'),
      icon: 'pi pi-shield',
      description: t('nav.desc.compliance'),
      routerLink: '/admin/compliance',
    });
  }

  // What whoever manages the store dresses a piece for sale with — TenantAdmin and StockOfficer only. Right
  // above Yönetim, the last block: a tool the tenant opens now and then, not a step of the sale.
  if (session.canManageStore()) {
    items.push({
      id: 'ai-studio',
      label: t('nav.aiStudio'),
      icon: 'pi pi-sparkles',
      description: t('nav.desc.aiStudio'),
      routerLink: '/ai-studio',
    });
  }

  if (session.isTenantAdmin()) {
    items.push({
      id: 'admin',
      label: t('nav.management'),
      icon: 'pi pi-cog',
      children: [
        {
          id: 'admin-stores',
          label: t('nav.stores'),
          icon: 'pi pi-shop',
          description: t('nav.desc.stores'),
          routerLink: '/admin/stores',
        },
        {
          id: 'vault-manage',
          label: t('nav.vaultManagement'),
          icon: 'pi pi-inbox',
          description: t('nav.desc.vaultManagement'),
          routerLink: '/my-vault/manage',
        },
        {
          id: 'admin-category-margins',
          label: t('nav.categoryMargins'),
          icon: 'pi pi-sliders-h',
          description: t('nav.desc.categoryMargins'),
          routerLink: '/admin/tenant-category-settings',
        },
        {
          id: 'admin-valuation',
          label: t('nav.valuationSettings'),
          icon: 'pi pi-percentage',
          description: t('nav.desc.valuationSettings'),
          routerLink: '/admin/valuation-settings',
        },
        {
          id: 'admin-price-screens',
          label: t('nav.priceScreens'),
          icon: 'pi pi-desktop',
          description: t('nav.desc.priceScreens'),
          routerLink: '/admin/price-screens',
        },
        // How the tenant invoices — a counter's fiş and an online order alike, so on every plan that has either.
        ...rowsIf(invoices, [
          {
            id: 'admin-invoicing',
            label: t('nav.invoicingSettings'),
            icon: 'pi pi-file-edit',
            description: t('nav.desc.invoicingSettings'),
            routerLink: '/admin/invoicing',
            module: null,
          },
        ]),
        ...rowsIf(!orderPanelAlone, [
          {
            id: 'admin-subscription',
            label: t('nav.subscriptionInfo'),
            icon: 'pi pi-credit-card',
            description: t('nav.desc.subscriptionInfo'),
            routerLink: '/admin/subscription',
            module: null,
          },
        ]),
        {
          id: 'admin-users',
          label: t('nav.userManagement'),
          icon: 'pi pi-users',
          description: t('nav.desc.userManagement'),
          routerLink: '/admin/users',
          module: null,
        },
        {
          id: 'admin-settings',
          label: t('nav.tenantSettings'),
          icon: 'pi pi-sliders-v',
          description: t('nav.desc.tenantSettings'),
          routerLink: '/admin/settings',
        },
      ],
    });
  }

  // SuperAdmin-only sections: AI Studio first, then platform tooling.
  if (session.isSuperAdmin()) {
    items.push(
      // AI Studio gets its own top-level group rather than more children under Platform Management.
      // Four entries is past the point where they read as a coherent product rather than a tail on a
      // list of unrelated platform tools — and the library link leaves /platform entirely.
      //
      // It sits ABOVE Platform Management because it is the curator's daily work: promoting looks,
      // tending the scene catalog, reading like rates. Everything below is occasional plumbing —
      // tenants, cache, plans — reached a few times a week at most. The menu should open on the job,
      // not on the tooling.
      {
        id: 'ai-studio-platform',
        label: t('nav.aiStudio'),
        icon: 'pi pi-sparkles',
        module: null,
        children: [
          {
            id: 'ai-studio-library',
            label: t('nav.aiStudioLibrary'),
            icon: 'pi pi-images',
            description: t('nav.desc.aiStudioLibrary'),
            routerLink: '/ai-studio/library',
          },
          {
            id: 'ai-studio-inspirations',
            label: t('nav.aiStudioInspirations'),
            icon: 'pi pi-star',
            description: t('nav.desc.aiStudioInspirations'),
            routerLink: '/platform/ai-studio-inspirations',
          },
          {
            id: 'ai-studio-directions',
            label: t('nav.aiStudioDirections'),
            icon: 'pi pi-palette',
            description: t('nav.desc.aiStudioDirections'),
            routerLink: '/platform/ai-studio-directions',
          },
          {
            id: 'ai-studio-stats',
            label: t('nav.aiStudioStats'),
            icon: 'pi pi-chart-bar',
            description: t('nav.desc.aiStudioStats'),
            routerLink: '/platform/ai-studio-stats',
          },
        ],
      },
      {
        id: 'platform',
        label: t('nav.platformManagement'),
        icon: 'pi pi-server',
        module: null,
        children: [
          {
            id: 'platform-dashboard',
            label: t('nav.dashboard'),
            icon: 'pi pi-chart-line',
            description: t('nav.desc.dashboard'),
            routerLink: '/platform/dashboard',
          },
          {
            id: 'platform-tenants',
            label: t('nav.tenantManagement'),
            icon: 'pi pi-building',
            description: t('nav.desc.tenantManagement'),
            routerLink: '/platform/tenants',
          },
          {
            id: 'platform-shortcode',
            label: t('nav.shortcodeUtility'),
            icon: 'pi pi-key',
            description: t('nav.desc.shortcodeUtility'),
            routerLink: '/platform/shortcode-utility',
          },
          {
            id: 'platform-freeze-list',
            label: t('nav.platformFreezeList'),
            icon: 'pi pi-list-check',
            description: t('nav.desc.platformFreezeList'),
            routerLink: '/platform/freeze-list',
          },
          {
            id: 'platform-cache',
            label: t('nav.cacheManagement'),
            icon: 'pi pi-database',
            description: t('nav.desc.cacheManagement'),
            routerLink: '/platform/cache',
          },
          {
            id: 'platform-users',
            label: t('nav.platformUsers'),
            icon: 'pi pi-users',
            description: t('nav.desc.platformUsers'),
            routerLink: '/platform/users',
          },
          {
            id: 'platform-plans',
            label: t('nav.subscriptionPlans'),
            icon: 'pi pi-id-card',
            description: t('nav.desc.subscriptionPlans'),
            routerLink: '/platform/subscription-plans',
          },
        ],
      },
    );
  }

  // Filtered after the plan is applied: a section can come out empty — every row of it dropped on a plan
  // without the counter — and an empty one would still draw its divider.
  return [[home], counter, [livePrices], orderTracking, marketplace, items]
    .map((section) => applyPlan(section, session, showLocked, alone))
    .filter((section) => section.length > 0);
}

/** Every entry in the menu, group headers and their children alike, in one flat walk. */
export function* flatten(items: readonly NavItem[]): Generator<NavItem> {
  for (const item of items) {
    yield item;
    if (item.children) yield* flatten(item.children);
  }
}
