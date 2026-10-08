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

  const signIn = (role: string, modules: TenantModule[]) =>
    session.setUser({
      id: 1,
      email: 'u@example.com',
      firstName: 'A',
      lastName: 'B',
      roles: [role],
      enabledModules: modules,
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

    expect(row('marketplace-ikas')?.unavailable).toBe('module');
    expect(row('products')?.unavailable).toBeUndefined();
    expect(row('customers')?.unavailable).toBeUndefined();
  });

  it('opens both on a plan with both', () => {
    signIn(AppRoles.TenantAdmin, ['Core', 'Marketplace']);

    expect(row('marketplace-ikas')?.unavailable).toBeUndefined();
    expect(row('products')?.unavailable).toBeUndefined();
  });

  it('on an online-orders-only plan, leaves the owner ikas and the account screens, the rest locked but shown', () => {
    signIn(AppRoles.TenantAdmin, ['Marketplace']);

    expect(openLeaves()).toEqual([
      'admin-invoicing',
      'admin-stores',
      'admin-subscription',
      'admin-users',
      'marketplace-ikas',
    ]);
    expect(row('products')?.unavailable).toBe('module');
    expect(row('customers')?.unavailable).toBe('module');
    expect(row('home')?.unavailable).toBe('module');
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
    // A purchase says what the shop paid for its goods; its endpoints refuse a seller, reads included.
    signIn(AppRoles.TenantAdmin, ['Core']);
    expect(row('stock-purchases')?.routerLink).toBe('/stock-purchases');

    signIn(AppRoles.StockOfficer, ['Core']);
    expect(row('stock-purchases')?.routerLink).toBe('/stock-purchases');

    signIn(AppRoles.StoreStaff, ['Core']);
    expect(row('stock-purchases')).toBeUndefined();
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
