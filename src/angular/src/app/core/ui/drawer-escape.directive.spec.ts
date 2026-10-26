import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Drawer } from 'primeng/drawer';
import { describe, expect, it } from 'vitest';
import { DrawerEscape } from './drawer-escape.directive';

/** A customer's drawer with one of their orders opened over it — the stack the order panel builds. */
@Component({
  imports: [Drawer, DrawerEscape],
  template: `
    <p-drawer appDrawerEscape [closeOnEscape]="false" [(visible)]="under">under</p-drawer>
    <p-drawer appDrawerEscape [closeOnEscape]="false" [(visible)]="over">over</p-drawer>
  `,
})
class TwoDrawers {
  readonly under = signal(false);
  readonly over = signal(false);
}

const escape = () =>
  document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

describe('DrawerEscape', () => {
  it('closes only the drawer on top, then the one under it', async () => {
    const fixture = TestBed.createComponent(TwoDrawers);
    const host = fixture.componentInstance;
    host.under.set(true);
    await fixture.whenStable();
    host.over.set(true);
    await fixture.whenStable();

    escape();
    await fixture.whenStable();
    expect(host.over()).toBe(false);
    expect(host.under()).toBe(true);

    escape();
    await fixture.whenStable();
    expect(host.under()).toBe(false);
  });
});
