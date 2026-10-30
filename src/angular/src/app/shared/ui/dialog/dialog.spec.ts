import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { AppDialog } from './dialog';

/**
 * Two things the compiler cannot see: that the house rules actually reach PrimeNG, and that both
 * content slots survive a close/reopen — PrimeNG destroys and re-creates them on every cycle, and a
 * dialog that reopens with no footer is unrecoverable for the user.
 */
@Component({
  imports: [AppDialog],
  template: `
    <app-dialog [(visible)]="open" title="Edit store" [busy]="busy()" width="max-w-2xl">
      <p data-testid="body">projected body</p>
      <ng-template #dialogFooter>
        <button data-testid="save" type="button">Save</button>
      </ng-template>
    </app-dialog>
  `,
})
class HostComponent {
  readonly open = signal(false);
  readonly busy = signal(false);
}

/** The standard footer, which only appears when the caller supplies no `#dialogFooter`. */
@Component({
  imports: [AppDialog],
  template: `
    <app-dialog
      [(visible)]="open"
      title="Edit store"
      [busy]="busy()"
      submitFor="theForm"
      submitLabel="Save"
    >
      <form id="theForm"><input /></form>
    </app-dialog>
  `,
})
class FormHostComponent {
  readonly open = signal(true);
  readonly busy = signal(false);
}

/** A dialog whose submit is itself a cancel: its leave button is not "Cancel". */
@Component({
  imports: [AppDialog],
  template: `
    <app-dialog
      [(visible)]="open"
      title="Cancel the order"
      submitFor="theForm"
      submitLabel="Cancel the order"
      cancelLabel="Keep it"
    >
      <form id="theForm"><input /></form>
    </app-dialog>
  `,
})
class CancelLabelHostComponent {
  readonly open = signal(true);
}

/** A dialog of tabs: what it holds differs in length from one tab to the next. */
@Component({
  imports: [AppDialog],
  template: `
    <app-dialog [(visible)]="open" title="Subscription" width="max-w-6xl" height="h-176">
      <p>a short tab</p>
    </app-dialog>
  `,
})
class TabbedHostComponent {
  readonly open = signal(true);
}

describe('AppDialog', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const query = (testId: string): Element | null =>
    document.body.querySelector(`[data-testid="${testId}"]`);
  const panel = (): Element | null => document.body.querySelector('[role="dialog"]');

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  const setOpen = async (open: boolean): Promise<void> => {
    host.open.set(open);
    await settle();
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

  it('renders the title, the body and the caller footer', async () => {
    await setOpen(true);

    expect(panel()?.textContent).toContain('Edit store');
    expect(query('body')?.textContent).toContain('projected body');
    expect(query('save')?.textContent).toContain('Save');
  });

  it('applies the width over w-full and never drags or resizes', async () => {
    await setOpen(true);

    expect(panel()?.classList.contains('w-full')).toBe(true);
    expect(panel()?.classList.contains('max-w-2xl')).toBe(true);
    // PrimeNG marks a resizable dialog with a handle and a draggable one via its header grip.
    expect(document.body.querySelector('.p-dialog-resizable')).toBeNull();
    expect(document.body.querySelector('.p-dialog-draggable')).toBeNull();
  });

  /**
   * A dialog is as tall as what it holds, which is right until what it holds changes under the user:
   * a dialog of tabs jumped in height at every tab. Given a height, the panel keeps it and PrimeNG
   * scrolls the content inside — the header stays where it was.
   */
  it('keeps the height it is given, and is sized by its content when given none', async () => {
    await setOpen(true);
    const sizedByContent = [...panel()!.classList].filter((name) => name.startsWith('h-'));
    await setOpen(false);

    const tabbed = TestBed.createComponent(TabbedHostComponent);
    tabbed.detectChanges();
    await tabbed.whenStable();
    tabbed.detectChanges();

    expect(sizedByContent).toEqual([]);
    expect(panel()?.classList.contains('h-176')).toBe(true);
    expect(panel()?.classList.contains('max-w-6xl')).toBe(true);
  });

  // PrimeNG writes `closeAriaLabel` straight onto the X and never reads the `aria.close` locale
  // entry, so an unbound input left every dialog in the app with an unnamed button.
  it('names the close button', async () => {
    await setOpen(true);

    const close = panel()?.querySelector('.p-dialog-close-button');
    expect(close?.getAttribute('aria-label')).toBe('common.close');
  });

  it('takes the close button away while busy', async () => {
    await setOpen(true);
    expect(panel()?.querySelector('[data-pc-group-section="headericon"]')).not.toBeNull();

    host.busy.set(true);
    await settle();

    expect(panel()?.querySelector('[data-pc-group-section="headericon"]')).toBeNull();
  });

  /**
   * `busy` means every exit, not some of them. A create closed before its response lands tells the
   * user nothing about whether it worked, and the obvious next move is to fill the form in again —
   * two products. Safe to lock because `REQUEST_TIMEOUT_MS` guarantees the operation ends.
   */
  it('locks both footer buttons while busy and spins the submit', async () => {
    const formFixture = TestBed.createComponent(FormHostComponent);
    formFixture.detectChanges();
    await formFixture.whenStable();
    formFixture.detectChanges();

    const footerButtons = (): HTMLButtonElement[] => [
      ...document.body.querySelectorAll<HTMLButtonElement>('.p-dialog-footer button'),
    ];
    expect(footerButtons()).toHaveLength(2);

    formFixture.componentInstance.busy.set(true);
    formFixture.detectChanges();
    await formFixture.whenStable();
    formFixture.detectChanges();

    const [cancel, submit] = footerButtons();
    expect(cancel.disabled).toBe(true);
    expect(submit.disabled).toBe(true);
    expect(submit.querySelector('i')?.className).toContain('pi-spin');
  });

  // "Cancel" beside "Cancel the order" asks which one cancels — the leave button takes its own words, and is the
  // house's cancel (`common.cancel`) when the caller gives none.
  it('words the leave button as the caller says, and "Cancel" otherwise', async () => {
    const footerLabels = (): string[] =>
      [...document.body.querySelectorAll<HTMLButtonElement>('.p-dialog-footer button')].map((b) =>
        b.textContent!.trim(),
      );

    const plain = TestBed.createComponent(FormHostComponent);
    plain.detectChanges();
    await plain.whenStable();
    plain.detectChanges();
    // The words come from the translation (its key until it has loaded): the leave button is the house's own.
    expect(footerLabels()[0]).toMatch(/cancel/i);
    expect(footerLabels()[1]).toBe('Save');
    plain.destroy();

    const named = TestBed.createComponent(CancelLabelHostComponent);
    named.detectChanges();
    await named.whenStable();
    named.detectChanges();
    expect(footerLabels()).toEqual(['Keep it', 'Cancel the order']);
  });

  it('brings both slots back after a close/reopen cycle', async () => {
    await setOpen(true);
    await setOpen(false);
    expect(query('save')).toBeNull();

    await setOpen(true);

    expect(query('body')?.textContent).toContain('projected body');
    expect(query('save')?.textContent).toContain('Save');
  });
});
