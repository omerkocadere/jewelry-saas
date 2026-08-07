import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { providePrimeNG } from 'primeng/config';
import { Dialog } from 'primeng/dialog';
import { beforeEach, describe, expect, it } from 'vitest';
import { DialogEscapeGuard } from './dialog-escape-guard.directive';

/**
 * The middle test is the whole point: PrimeNG decides Escape once, at open time, so a dialog that
 * opens closable keeps dismissing on Escape after it locks. Without the guard it fails; the other
 * two are there to prove the guard did not simply disable Escape.
 */
@Component({
  imports: [Dialog, DialogEscapeGuard],
  template: `
    <p-dialog [appEscapeGuard]="!busy()" [(visible)]="open" [closable]="!busy()" header="Save">
      <p>body</p>
    </p-dialog>
  `,
})
class HostComponent {
  readonly open = signal(false);
  readonly busy = signal(false);
}

describe('DialogEscapeGuard', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  /** On `body`, not on `document`: a listener on the event's own target fires in registration
   *  order regardless of phase, which is not the ordering a real key press produces. */
  const pressEscape = async (): Promise<void> => {
    document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({})],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    host.open.set(true);
    await settle();
  });

  it('leaves Escape alone while the dialog is closable', async () => {
    await pressEscape();

    expect(host.open()).toBe(false);
  });

  it('swallows Escape once the dialog locks after opening', async () => {
    host.busy.set(true);
    await settle();

    await pressEscape();

    expect(host.open()).toBe(true);
  });

  it('hands Escape back when the dialog unlocks', async () => {
    host.busy.set(true);
    await settle();
    await pressEscape();

    host.busy.set(false);
    await settle();
    await pressEscape();

    expect(host.open()).toBe(false);
  });
});
