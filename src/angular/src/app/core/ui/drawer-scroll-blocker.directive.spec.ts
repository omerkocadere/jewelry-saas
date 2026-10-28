import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Drawer } from 'primeng/drawer';
import { unblockBodyScroll } from 'primeng/dom';
import { afterEach, describe, expect, it } from 'vitest';
import { DrawerScrollBlocker } from './drawer-scroll-blocker.directive';

/** A customer's drawer with one of their orders opened over it — both lock the page behind them. */
@Component({
  imports: [Drawer, DrawerScrollBlocker],
  template: `
    <p-drawer appScrollBlocker [blockScroll]="true" [(visible)]="under">under</p-drawer>
    <p-drawer appScrollBlocker [blockScroll]="true" [(visible)]="over">over</p-drawer>
  `,
})
class TwoDrawers {
  readonly under = signal(false);
  readonly over = signal(false);
}

const locked = () => document.body.classList.contains('p-overflow-hidden');

/** What PrimeNG's drawer does once its close has played out (`Drawer.destroyModal`): it lets go of the page. */
async function primeNgUnlocks(): Promise<void> {
  unblockBodyScroll();
  await new Promise((resolve) => setTimeout(resolve));
}

describe('DrawerScrollBlocker', () => {
  afterEach(() => document.body.classList.remove('p-overflow-hidden'));

  it('keeps the page locked while a drawer under the one that closed is still open', async () => {
    const fixture = TestBed.createComponent(TwoDrawers);
    const host = fixture.componentInstance;
    host.under.set(true);
    host.over.set(true);
    await fixture.whenStable();

    host.over.set(false);
    await fixture.whenStable();
    await primeNgUnlocks();

    expect(locked()).toBe(true);
  });

  it('lets the page go once the last drawer closes', async () => {
    const fixture = TestBed.createComponent(TwoDrawers);
    const host = fixture.componentInstance;
    host.under.set(true);
    await fixture.whenStable();

    host.under.set(false);
    await fixture.whenStable();
    await primeNgUnlocks();

    expect(locked()).toBe(false);
  });
});
