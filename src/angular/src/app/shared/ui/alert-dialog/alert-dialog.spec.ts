import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { AlertDialog } from './alert-dialog';

/**
 * These cover the one thing the compiler cannot: that the caller's footer survives the dialog being
 * closed and reopened.
 *
 * PrimeNG only instantiates its footer slot while the dialog is open, so that template is destroyed
 * and re-created on every open/close cycle. The first version of AlertDialog projected the footer
 * with `<ng-content>` inside that slot, which is precisely the arrangement where projected nodes can
 * fail to come back on the second render — invisible to `ng build`, and a confirm dialog with no
 * buttons is unrecoverable for the user.
 */
@Component({
  imports: [AlertDialog],
  template: `
    <app-alert-dialog [(visible)]="open" header="Delete it?" message="This cannot be undone.">
      <p data-testid="body">projected body</p>
      <ng-template #alertFooter>
        <button data-testid="accept" type="button">Yes</button>
      </ng-template>
    </app-alert-dialog>
  `,
})
class HostComponent {
  readonly open = signal(false);
}

describe('AlertDialog', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const query = (testId: string): Element | null =>
    document.body.querySelector(`[data-testid="${testId}"]`);

  const setOpen = async (open: boolean): Promise<void> => {
    host.open.set(open);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({}), provideTranslocoTesting({ common: { cancel: 'Cancel' } })],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('renders nothing while closed', () => {
    expect(query('accept')).toBeNull();
  });

  it('renders the projected body and the forwarded footer when opened', async () => {
    await setOpen(true);

    expect(query('body')?.textContent).toContain('projected body');
    expect(query('accept')?.textContent).toContain('Yes');
  });

  it('names the panel from the header, with no dangling aria-labelledby', async () => {
    await setOpen(true);

    // The header element that `aria-labelledby` would point at never renders (showHeader is false),
    // so the name has to come from aria-label instead.
    const panel = document.body.querySelector('[role="dialog"]');
    expect(panel?.getAttribute('aria-label')).toBe('Delete it?');
    expect(panel?.getAttribute('aria-labelledby')).toBeNull();
  });

  it('brings the footer back after a close/reopen cycle', async () => {
    await setOpen(true);
    expect(query('accept')).not.toBeNull();

    await setOpen(false);
    expect(query('accept')).toBeNull();

    await setOpen(true);
    expect(query('accept')?.textContent).toContain('Yes');
  });
});
