import { TestBed } from '@angular/core/testing';
import type { UserProfileDto } from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';
import { SessionStore, SubscriptionStore } from '@core/state';
import { beforeEach, describe, expect, it } from 'vitest';
import { flatten, getMenuItems, type NavItem } from './menu-items';

const t = (key: string) => key;

describe('getMenuItems', () => {
  let session: SessionStore;
  let subscription: SubscriptionStore;

  beforeEach(() => {
    session = TestBed.inject(SessionStore);
    subscription = TestBed.inject(SubscriptionStore);
    // Before the first API response the store is PaymentOnly, which draws no menu at all.
    subscription.updateSubscriptionState('Active', 'Full', 30);
  });

  const signIn = (
    role: string,
    modules: TenantModule[],
    complianceEnabled = true,
    dhlExportOn = false,
  ) =>
    session.setUser({
      id: 1,
      email: 'u@example.com',
      firstName: 'A',
      lastName: 'B',
      roles: [role],
      enabledModules: modules,
      complianceEnabled,
      dhlExportOn,
    } as unknown as UserProfileDto);

  const rows = (): NavItem[] => [...flatten(getMenuItems(session, subscription, t).flat())];
  const row = (id: string) => rows().find((item) => item.id === id);
  const openLeaves = () =>
    rows()
      .filter((item) => item.routerLink && !item.unavailable)
      .map((item) => item.id)
      .sort();

  it('opens everything but the online orders on a counter-only plan', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);

    expect(row('marketplace-group')?.unavailable).toBe('module');
    expect(row('products')?.unavailable).toBeUndefined();
    expect(row('customers')?.unavailable).toBeUndefined();
  });

  /**
   * A heading that still drew its chevron over four locked rows read as something to open, and opened on
   * nothing. With every row under it locked it is locked with them, and the menu is that much shorter.
   */
  it('locks a heading whose every row is locked, as one row with nothing under it', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);

    // The online orders are one heading over one row: on a counter-only plan, one locked row.
    expect(row('marketplace-group')?.unavailable).toBe('module');
    expect(row('marketplace-group')?.children).toBeUndefined();
    expect(row('marketplace-ikas')).toBeUndefined();
  });

  it('leaves a heading open while one row under it still opens', () => {
    signIn(AppRoles.TenantAdmin, ['Marketplace']);

    // Yönetim keeps the users, the subscription and the invoicing settings on every plan; the counter's
    // settings beside them — the stores among them — are not drawn at all on a plan without the counter.
    expect(row('admin')?.unavailable).toBeUndefined();
    expect(row('admin')?.children?.map((child) => child.id)).toEqual([
      'admin-invoicing',
      'admin-subscription',
      'admin-users',
    ]);
    expect(row('admin-stores')).toBeUndefined();
    expect(row('vault-manage')).toBeUndefined();
  });

  /**
   * The menu of a one-module plan is that module, so a heading over its rows names what the tenant already
   * knows and costs a tap to open. Yönetim is not the module's heading — it holds the account screens — and stays.
   */
  it('draws a one-module plan’s rows with no heading over them', () => {
    signIn(AppRoles.TenantAdmin, ['OrderTracking']);

    expect(row('order-tracking-group')).toBeUndefined();
    expect(sectionOf('order-tracking-orders')).toEqual([
      'order-tracking-orders',
      'order-tracking-new',
      'order-tracking-customers',
      'order-tracking-settings',
    ]);
    expect(openLeaves()).toContain('order-tracking-orders');
    // The order panel invoices nothing and shows no subscription: Yönetim is left with the users, drawn as that one row
    // (owner, 2026-11-05) — no heading to open over it.
    expect(row('admin')).toBeUndefined();
    expect(row('admin-users')).toMatchObject({ routerLink: '/admin/users' });
    expect(row('admin-invoicing')).toBeUndefined();
    expect(row('admin-subscription')).toBeUndefined();

    signIn(AppRoles.StoreStaff, ['OrderTracking']);
    expect(sectionOf('order-tracking-orders')).toEqual([
      'order-tracking-orders',
      'order-tracking-new',
      'order-tracking-customers',
    ]);

    signIn(AppRoles.TenantAdmin, ['Marketplace']);
    expect(row('marketplace-group')).toBeUndefined();
    expect(sectionOf('marketplace-ikas')).toEqual(['marketplace-ikas']);
    expect(row('marketplace-ikas')?.unavailable).toBeUndefined();
  });

  describe('Kargolar', () => {
    const orderTrackingIds = () =>
      row('order-tracking-group')?.children?.map((child) => child.id) ?? [];

    it('sits right above Katalog ve Ayarlar while the DHL switch is on, for every tenant role', () => {
      for (const role of [AppRoles.TenantAdmin, AppRoles.StockOfficer, AppRoles.StoreStaff]) {
        signIn(role, ['Core', 'OrderTracking'], true, true);

        // The settings are the owner's: the roles without them have Kargolar as their last row.
        const ids = orderTrackingIds();
        const settingsAt = ids.indexOf('order-tracking-settings');
        expect(ids.indexOf('order-tracking-parcels')).toBe(
          settingsAt === -1 ? ids.length - 1 : settingsAt - 1,
        );
        expect(row('order-tracking-parcels')).toMatchObject({
          label: 'nav.orderTrackingParcels',
          description: 'nav.desc.orderTrackingParcels',
          icon: 'pi pi-truck',
          routerLink: '/order-tracking/parcels',
        });
        expect(row('order-tracking-parcels')?.unavailable).toBeUndefined();
      }
    });

    it('is not drawn while the switch is off', () => {
      signIn(AppRoles.TenantAdmin, ['Core', 'OrderTracking'], true, false);

      expect(row('order-tracking-parcels')).toBeUndefined();
      expect(orderTrackingIds()).toContain('order-tracking-orders');
    });

    it('follows the switch when the session says it changed', () => {
      signIn(AppRoles.TenantAdmin, ['Core', 'OrderTracking'], true, false);
      expect(row('order-tracking-parcels')).toBeUndefined();

      session.setDhlExportOn(true);
      expect(row('order-tracking-parcels')).toBeDefined();

      session.setDhlExportOn(false);
      expect(row('order-tracking-parcels')).toBeUndefined();
    });

    it('is not drawn on a plan without the order panel, whatever the profile says', () => {
      signIn(AppRoles.TenantAdmin, ['Core'], true, true);

      // The counter's plan sees the panel locked, one row with nothing under it.
      expect(row('order-tracking-parcels')).toBeUndefined();
      expect(row('order-tracking-group')?.unavailable).toBe('module');

      signIn(AppRoles.TenantAdmin, ['Marketplace'], true, true);
      expect(row('order-tracking-parcels')).toBeUndefined();
    });

    it('stands among the order panel’s rows when the plan is that module alone', () => {
      signIn(AppRoles.StoreStaff, ['OrderTracking'], true, true);

      expect(sectionOf('order-tracking-orders')).toEqual([
        'order-tracking-orders',
        'order-tracking-new',
        'order-tracking-customers',
        'order-tracking-parcels',
      ]);

      signIn(AppRoles.TenantAdmin, ['OrderTracking'], true, true);

      expect(sectionOf('order-tracking-orders')).toEqual([
        'order-tracking-orders',
        'order-tracking-new',
        'order-tracking-customers',
        'order-tracking-parcels',
        'order-tracking-settings',
      ]);
    });

    it('is not drawn for a SuperAdmin, who has no tenant', () => {
      signIn(AppRoles.SuperAdmin, [], true, false);

      expect(row('order-tracking-parcels')).toBeUndefined();
    });
  });

  it('keeps each module’s heading on two modules without the counter: it tells them apart', () => {
    signIn(AppRoles.TenantAdmin, ['OrderTracking', 'Marketplace']);

    expect(row('order-tracking-group')?.children).toHaveLength(4);
    expect(row('marketplace-group')?.children?.map((child) => child.id)).toEqual([
      'marketplace-ikas',
    ]);
  });

  it('keeps the heading beside the counter, where the module is one of several', () => {
    signIn(AppRoles.TenantAdmin, ['Core', 'OrderTracking']);

    expect(row('order-tracking-group')?.children).toHaveLength(4);
    expect(row('order-tracking-group')?.unavailable).toBeUndefined();
  });

  it('draws a plan without the counter only its own rows: no lock, no heading over nothing', () => {
    signIn(AppRoles.TenantAdmin, ['Marketplace']);

    expect(rows().filter((item) => item.unavailable)).toEqual([]);
    for (const id of [
      'home',
      'products',
      'reports-group',
      'counterparties-group',
      'vault-group',
      'banking',
    ]) {
      expect(row(id)).toBeUndefined();
    }
  });

  it('leaves no empty section behind, so no divider is drawn over nothing', () => {
    signIn(AppRoles.StoreStaff, ['Marketplace']);

    expect(getMenuItems(session, subscription, t).every((section) => section.length > 0)).toBe(
      true,
    );
    expect(getMenuItems(session, subscription, t)).toHaveLength(1);
  });

  it('opens both on a plan with both', () => {
    signIn(AppRoles.TenantAdmin, ['Core', 'Marketplace']);

    expect(row('marketplace-ikas')?.unavailable).toBeUndefined();
    expect(row('products')?.unavailable).toBeUndefined();
  });

  it('on an online-orders-only plan, leaves the owner ikas and the account screens, and draws nothing else', () => {
    signIn(AppRoles.TenantAdmin, ['Marketplace']);

    expect(openLeaves()).toEqual([
      'admin-invoicing',
      'admin-subscription',
      'admin-users',
      'invoices',
      'marketplace-ikas',
    ]);
    expect(rows().filter((item) => item.routerLink)).toHaveLength(5);
  });

  it('opens the invoicing settings to the owner on a counter-only plan too: a fiş is invoiced as an order is', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);

    expect(row('admin-invoicing')?.unavailable).toBeUndefined();
    expect(row('admin-invoicing')?.routerLink).toBe('/admin/invoicing');
  });

  it('keeps the invoicing settings the owner’s: a stock officer issues invoices and sets none up', () => {
    signIn(AppRoles.StockOfficer, ['Core', 'Marketplace']);

    expect(row('admin-invoicing')).toBeUndefined();
  });

  it('gives the invoice list to the owner alone, on any plan: it reads the whole tenant', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);
    expect(row('invoices')?.unavailable).toBeUndefined();
    expect(row('invoices')?.routerLink).toBe('/invoices');

    signIn(AppRoles.StockOfficer, ['Core', 'Marketplace']);
    expect(row('invoices')).toBeUndefined();
  });

  // The order panel invoices nothing, so on a plan that is that module alone the owner's list would never fill (owner,
  // 2026-11-05). Any plan that also has the counter or the online orders keeps it.
  it('leaves the invoice list, its settings and the subscription off a plan that is the order panel alone, and keeps them on any other', () => {
    signIn(AppRoles.TenantAdmin, ['OrderTracking']);
    expect(row('invoices')).toBeUndefined();
    expect(row('admin-invoicing')).toBeUndefined();

    signIn(AppRoles.TenantAdmin, ['OrderTracking', 'Marketplace']);
    expect(row('invoices')?.routerLink).toBe('/invoices');
    expect(row('admin-invoicing')?.routerLink).toBe('/admin/invoicing');
    expect(row('admin-subscription')?.routerLink).toBe('/admin/subscription');

    signIn(AppRoles.TenantAdmin, ['Core', 'OrderTracking']);
    expect(row('invoices')?.routerLink).toBe('/invoices');
    expect(row('admin-invoicing')?.routerLink).toBe('/admin/invoicing');
    expect(row('admin-subscription')?.routerLink).toBe('/admin/subscription');
    // Yönetim stays a heading wherever it holds more than the users.
    expect(row('admin')?.children?.map((child) => child.id)).toContain('admin-users');
  });

  it('puts Yeni Satış right above Faturalar, and AI Studio right above Yönetim', () => {
    signIn(AppRoles.TenantAdmin, ['Core', 'Marketplace']);

    const ids = getMenuItems(session, subscription, t)
      .flat()
      .map((item) => item.id);

    expect(ids[ids.indexOf('invoices') - 1]).toBe('pos');
    expect(ids[ids.indexOf('admin') - 1]).toBe('ai-studio');
  });

  it('shows the owner the Uyum row only while MASAK is on for the tenant', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);
    expect(row('compliance')?.routerLink).toBe('/admin/compliance');

    signIn(AppRoles.TenantAdmin, ['Core'], false);
    expect(row('compliance')).toBeUndefined();
  });

  it('on an online-orders-only plan, leaves the counter staff ikas alone', () => {
    signIn(AppRoles.StoreStaff, ['Marketplace']);

    expect(openLeaves()).toEqual(['marketplace-ikas']);
  });

  it('shows the counter staff the online orders when the plan has them', () => {
    signIn(AppRoles.StoreStaff, ['Core', 'Marketplace']);

    expect(row('marketplace-ikas')?.unavailable).toBeUndefined();
  });

  it('shows a platform admin, who has no plan, no online orders and no locks', () => {
    signIn(AppRoles.SuperAdmin, []);

    expect(row('marketplace-group')).toBeUndefined();
    expect(row('products')?.unavailable).toBeUndefined();
  });

  it('shows goods bought by weight to whoever manages the store, and not to the counter', () => {
    // A purchase says what the tenant paid for its goods; its endpoints refuse a seller, reads included.
    signIn(AppRoles.TenantAdmin, ['Core']);
    expect(row('stock-purchases')?.routerLink).toBe('/stock-purchases');

    signIn(AppRoles.StockOfficer, ['Core']);
    expect(row('stock-purchases')?.routerLink).toBe('/stock-purchases');

    signIn(AppRoles.StoreStaff, ['Core']);
    expect(row('stock-purchases')).toBeUndefined();
  });

  /** The ids of the section a row sits in, top to bottom — group headings by their own id. */
  const sectionOf = (id: string) =>
    getMenuItems(session, subscription, t)
      .find((section) => section.some((item) => item.id === id))
      ?.map((item) => item.id);

  it('puts the product transfers and the count straight under the products and the kiosk, for those who manage the store', () => {
    for (const role of [AppRoles.TenantAdmin, AppRoles.StockOfficer]) {
      signIn(role, ['Core']);

      expect(sectionOf('products')).toEqual(['products', 'kiosk', 'transfers', 'inventory']);
    }

    // A seller moves no stock between stores and counts none: the counter's two rows.
    signIn(AppRoles.StoreStaff, ['Core']);
    expect(sectionOf('products')).toEqual(['products', 'kiosk']);
  });

  it('lists the goods bought under the fişler: what the tenant sold, then what it bought', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);

    const below = sectionOf('sales')!;
    expect(below.slice(below.indexOf('sales'), below.indexOf('sales') + 2)).toEqual([
      'sales',
      'stock-purchases',
    ]);
    expect(below[0]).toBe('pos');
  });

  it('gives the suppliers a row of their own, under a heading that names both kinds of card', () => {
    // A wholesaler is not a customer: it is listed and added under its own name, by those the
    // server shows a supplier's card to at all.
    for (const role of [AppRoles.TenantAdmin, AppRoles.StockOfficer]) {
      signIn(role, ['Core']);

      expect(row('suppliers')?.routerLink).toBe('/suppliers');
      expect(row('counterparties-group')?.label).toBe('nav.cardsGroup');
      expect(row('counterparties-group')?.children?.map((child) => child.id)).toEqual([
        'customers',
        'suppliers',
        'counterparty-balances',
        'counterparty-tags',
      ]);
    }
  });

  it('leaves a seller the customers alone, under the customers’ own heading', () => {
    signIn(AppRoles.StoreStaff, ['Core']);

    expect(row('suppliers')).toBeUndefined();
    expect(row('counterparties-group')?.label).toBe('nav.customersGroup');
    expect(row('customers')?.routerLink).toBe('/customers');
  });

  it('gathers the owner’s reports under one heading: the closing screen, the sales analysis and the stock report', () => {
    signIn(AppRoles.TenantAdmin, ['Core']);

    expect(row('reports-group')?.children?.map((child) => child.id)).toEqual([
      'day-summary',
      'sales-analysis',
      'stock-report',
    ]);
    expect(row('sales-analysis')?.routerLink).toBe('/reports/sales');
    expect(row('stock-report')?.routerLink).toBe('/reports/stock');
  });

  it('gives a seller the closing screen as a row of its own, and neither of the owner’s reports', () => {
    signIn(AppRoles.StoreStaff, ['Core']);

    // A heading to open with one screen under it is a tap that buys nothing at closing time — and the
    // two long views would bounce a seller, whose role their endpoints refuse.
    expect(row('reports-group')).toBeUndefined();
    expect(row('day-summary')?.routerLink).toBe('/sales/summary');
    expect(row('sales-analysis')).toBeUndefined();
    expect(row('stock-report')).toBeUndefined();
  });

  it('names the first row for the screen its reader lands on', () => {
    // One address, two screens: the owner's is the report of the day, a seller's is their shortcuts.
    signIn(AppRoles.TenantAdmin, ['Core']);
    expect(row('home')?.label).toBe('nav.today');

    signIn(AppRoles.StoreStaff, ['Core']);
    expect(row('home')?.label).toBe('nav.home');
  });

  it('draws nothing while the plan is payment-only', () => {
    signIn(AppRoles.TenantAdmin, ['Marketplace']);
    subscription.updateSubscriptionState('Suspended', 'PaymentOnly', null);

    expect(rows()).toEqual([]);
  });
});
