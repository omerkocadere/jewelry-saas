import { TestBed } from '@angular/core/testing';
import type { OrderLinkDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { DuplicateIcon, fromDuplicateIcon } from './duplicate-icon';

const link = (number: number): OrderLinkDto => ({
  id: number - 1000,
  number,
  kind: 'NewSale',
  status: 'Open',
});

async function render(duplicates: OrderLinkDto[]) {
  await TestBed.configureTestingModule({
    imports: [DuplicateIcon],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({ 'orderTracking.duplicate.icon': 'Mükerrer olabilir: {{numbers}}' }),
    ],
  }).compileComponents();
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DuplicateIcon);
  fixture.componentRef.setInput('duplicates', duplicates);
  fixture.detectChanges();
  await fixture.whenStable();
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  return { host: fixture.nativeElement as HTMLElement, settle };
}

describe('DuplicateIcon', () => {
  // The popover places itself with media queries; jsdom has none.
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  afterEach(() => document.querySelectorAll('.p-popover').forEach((panel) => panel.remove()));

  it('shows nothing without duplicates', async () => {
    const { host } = await render([]);

    expect(host.querySelector('.pi-clone')).toBeNull();
    expect(host.querySelector('button')).toBeNull();
  });

  it('names the other orders in its label', async () => {
    const { host } = await render([link(1006), link(1010)]);

    expect(host.querySelector('.pi-clone')).not.toBeNull();
    expect(host.querySelector('button')?.getAttribute('aria-label')).toBe(
      'Mükerrer olabilir: #1006, #1010',
    );
  });

  // A phone has no hover: the tap opens the words. The tap is not stopped at the icon — PrimeNG closes an open
  // popover from a click on the page, and a stopped tap left the first icon's words open under the second's. The row
  // under the icon tells the tap apart instead (`fromDuplicateIcon`).
  it('opens the words on a tap, and lets the tap reach the row', async () => {
    const { host, settle } = await render([link(1006)]);
    const row = vi.fn();
    host.addEventListener('click', row);

    host.querySelector('button')!.click();
    await settle();

    await vi.waitFor(() =>
      expect(document.querySelector('.p-popover')?.textContent).toContain(
        'Mükerrer olabilir: #1006',
      ),
    );
    expect(row).toHaveBeenCalledTimes(1);
  });

  // On a phone a row tap opens the order's drawer, and PrimeNG's own close-on-click never saw it: the words stayed open
  // under the drawer. Any press outside the icon and its words closes them, before the page handles it.
  it('closes the words on a press outside them, and keeps them on a press inside', async () => {
    const { host, settle } = await render([link(1006)]);
    host.querySelector('button')!.click();
    await settle();
    await vi.waitFor(() => expect(document.querySelector('.p-popover')).not.toBeNull());

    const press = (target: Element) =>
      target.dispatchEvent(new MouseEvent('pointerdown', { bubbles: true, cancelable: true }));
    press(document.querySelector('.p-popover p')!);
    await settle();
    expect(document.querySelector('.p-popover')).not.toBeNull();

    // A row that stops the event on its way up still closes them: the press is taken on the way down.
    const row = document.createElement('div');
    row.addEventListener('pointerdown', (event) => event.stopPropagation());
    document.body.appendChild(row);
    press(row);
    await settle();
    await vi.waitFor(() => expect(document.querySelector('.p-popover')).toBeNull());
    row.remove();
  });

  it('tells a tap elsewhere on the row from a tap on the icon', () => {
    const row = document.createElement('tr');
    row.innerHTML = '<td><span>#1005</span><app-duplicate-icon><i></i></app-duplicate-icon></td>';
    const at = (selector: string) => {
      const event = new MouseEvent('click', { bubbles: true });
      row.querySelector(selector)!.dispatchEvent(event);
      return event;
    };

    expect(fromDuplicateIcon(at('i'))).toBe(true);
    expect(fromDuplicateIcon(at('span'))).toBe(false);
  });
});
