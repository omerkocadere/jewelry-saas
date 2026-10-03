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

  it('draws nothing while the plan is payment-only', () => {
    signIn(AppRoles.TenantAdmin, ['Marketplace']);
    subscription.updateSubscriptionState('Suspended', 'PaymentOnly', null);

    expect(rows()).toEqual([]);
  });
});
