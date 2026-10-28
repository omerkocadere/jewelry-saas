import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { DuplicateOrderDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { DuplicateIcon, fromDuplicateIcon } from './duplicate-icon';

const link = (
  number: number,
  orderedAt = '2026-10-18T09:00:00Z',
  status: DuplicateOrderDto['status'] = 'Open',
): DuplicateOrderDto => ({ id: number - 1000, number, status, orderedAt });

async function render(duplicates: DuplicateOrderDto[], isMobile: boolean) {
  await TestBed.configureTestingModule({
    imports: [DuplicateIcon],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({
        'orderTracking.duplicate.icon': 'Mükerrer olabilir: {{numbers}}',
        'orderTracking.duplicate.title': 'Mükerrer olabilir',
        'orderTracking.status.Open': 'Hazırlanıyor',
        'orderTracking.status.Shipped': 'Kargoda',
      }),
      { provide: NavigationStore, useValue: { isMobile: signal(isMobile) } },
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

/** Each line of the words, its parts with their spacing folded to one space. */
const linesOf = (panel: Element | null) =>
  [...(panel?.querySelectorAll('[data-line]') ?? [])].map((line) =>
    [...line.children].map((part) => part.textContent!.trim()).join(' '),
  );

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

  afterEach(() =>
    document.querySelectorAll('.p-popover, .p-tooltip').forEach((panel) => panel.remove()),
  );

  for (const [screen, isMobile] of [
    ['phone', true],
    ['desk', false],
  ] as const) {
    it(`shows nothing without duplicates (${screen})`, async () => {
      const { host } = await render([], isMobile);

      expect(host.querySelector('.pi-clone')).toBeNull();
      expect(host.querySelector('button')).toBeNull();
    });

    it(`names the other orders in its label (${screen})`, async () => {
      const { host } = await render([link(1006), link(1010)], isMobile);

      expect(host.querySelector('.pi-clone')).not.toBeNull();
      expect(host.querySelector('button')?.getAttribute('aria-label')).toBe(
        'Mükerrer olabilir: #1006, #1010',
      );
    });
  }

  // The words: "Mükerrer olabilir", then one line per other order — its number, its day, where it stands — set apart
  // by spacing, never by "·".
  const WORDS = ['#1006 18.10.2026 Hazırlanıyor', '#1010 21.10.2026 Kargoda'];
  const others = () => [link(1006), link(1010, '2026-10-21T09:00:00Z', 'Shipped')];

  // A desk has a pointer: the words come on hover, as a tooltip, and a click on the icon adds nothing.
  it('shows the words on hover at a desk, and opens nothing on a click', async () => {
    const { host, settle } = await render(others(), false);
    const button = host.querySelector('button')!;

    button.dispatchEvent(new MouseEvent('mouseenter'));
    await settle();

    await vi.waitFor(() => expect(document.querySelector('.p-tooltip')).not.toBeNull());
    const tooltip = document.querySelector('.p-tooltip')!;
    expect(tooltip.querySelector('[data-title]')?.textContent?.trim()).toBe('Mükerrer olabilir');
    expect(linesOf(tooltip)).toEqual(WORDS);
    expect(tooltip.textContent).not.toContain('·');

    button.click();
    await settle();
    expect(document.querySelector('.p-popover')).toBeNull();
  });

  // A phone has no hover: the tap opens the words. The tap is not stopped at the icon — PrimeNG closes an open
  // popover from a click on the page, and a stopped tap left the first icon's words open under the second's. The row
  // under the icon tells the tap apart instead (`fromDuplicateIcon`).
  it('opens the words on a tap on a phone, and lets the tap reach the row', async () => {
    const { host, settle } = await render(others(), true);
    const row = vi.fn();
    host.addEventListener('click', row);

    host.querySelector('button')!.click();
    await settle();

    await vi.waitFor(() => expect(document.querySelector('.p-popover')).not.toBeNull());
    const popover = document.querySelector('.p-popover')!;
    expect(popover.querySelector('[data-title]')?.textContent?.trim()).toBe('Mükerrer olabilir');
    expect(linesOf(popover)).toEqual(WORDS);
    expect(popover.textContent).not.toContain('·');
    expect(document.querySelector('.p-tooltip')).toBeNull();
    expect(row).toHaveBeenCalledTimes(1);
  });

  // On a phone a row tap opens the order's drawer, and PrimeNG's own close-on-click never saw it: the words stayed open
  // under the drawer. Any press outside the icon and its words closes them, before the page handles it.
  it('closes the words on a press outside them, and keeps them on a press inside', async () => {
    const { host, settle } = await render([link(1006)], true);
    host.querySelector('button')!.click();
    await settle();
    await vi.waitFor(() => expect(document.querySelector('.p-popover')).not.toBeNull());

    const press = (target: Element) =>
      target.dispatchEvent(new MouseEvent('pointerdown', { bubbles: true, cancelable: true }));
    press(document.querySelector('.p-popover [data-line]')!);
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
