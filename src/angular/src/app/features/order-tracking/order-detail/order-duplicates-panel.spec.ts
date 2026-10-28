import { TestBed } from '@angular/core/testing';
import type { DuplicateOrderDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it, vi } from 'vitest';
import { OrderDuplicatesPanel } from './order-duplicates-panel';

const other = (
  number: number,
  orderedAt: string,
  status: DuplicateOrderDto['status'] = 'Open',
): DuplicateOrderDto => ({ id: number - 1000, number, status, orderedAt });

async function render(
  duplicates: DuplicateOrderDto[],
  dismissedAt: string | null = null,
  busy = false,
  answering = false,
) {
  await TestBed.configureTestingModule({
    imports: [OrderDuplicatesPanel],
    providers: [providePrimeNG({}), provideTranslocoTesting()],
  }).compileComponents();
  const fixture = TestBed.createComponent(OrderDuplicatesPanel);
  fixture.componentRef.setInput('duplicates', duplicates);
  fixture.componentRef.setInput('dismissedAt', dismissedAt);
  fixture.componentRef.setInput('busy', busy);
  fixture.componentRef.setInput('answering', answering);
  const opened = vi.fn();
  const answered = vi.fn();
  const compared = vi.fn();
  fixture.componentInstance.opened.subscribe(opened);
  fixture.componentInstance.answered.subscribe(answered);
  fixture.componentInstance.compared.subscribe(compared);
  fixture.detectChanges();
  await fixture.whenStable();
  const host = fixture.nativeElement as HTMLElement;
  /** A real button, found by what it says. */
  const button = (label: string) =>
    [...host.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
      b.textContent!.includes(label),
    );
  return { host, opened, answered, compared, button };
}

describe('OrderDuplicatesPanel', () => {
  // One quiet row, however many other orders: a warning tag, each other order's number a link that opens it, a button
  // that compares them side by side and one that says it is not one — no message box, nothing that animates in.
  it('draws one row: a warning tag, every other order a link opening it, and the compare and dismiss buttons', async () => {
    const { host, opened, answered, compared, button } = await render([
      other(1010, '2026-10-21T09:00:00Z', 'Shipped'),
      other(1006, '2026-10-18T09:00:00Z'),
      other(666, '2026-10-12T09:00:00Z', 'Delivered'),
    ]);

    expect(host.querySelector('p-message')).toBeNull();
    const tag = host.querySelector('p-tag')!;
    expect(tag.textContent).toContain('orderTracking.duplicate.title');
    expect(tag.classList).toContain('p-tag-warn');
    const links = [...host.querySelectorAll<HTMLButtonElement>('button[data-other]')];
    expect(links.map((link) => link.textContent!.trim())).toEqual(['#1010', '#1006', '#666']);
    expect(host.textContent).not.toContain('·');

    links[2].click();
    expect(opened).toHaveBeenCalledWith(-334);

    const compare = button('orderTracking.duplicate.compare')!;
    expect(compare.classList).toContain('p-button-outlined');
    expect(compare.classList).toContain('p-button-sm');
    // Two actions, two colours: look (info), and settle the warning (success).
    expect(compare.classList).toContain('p-button-info');
    expect(compare.querySelector('i')!.className).toContain('pi-table');
    compare.click();
    expect(compared).toHaveBeenCalledOnce();

    const dismiss = button('orderTracking.duplicate.dismiss')!;
    expect(dismiss.classList).toContain('p-button');
    expect(dismiss.classList).toContain('p-button-outlined');
    expect(dismiss.classList).toContain('p-button-sm');
    expect(dismiss.classList).toContain('p-button-success');
    dismiss.click();
    expect(answered).toHaveBeenCalledWith(true);
  });

  // Dismissed: no warning — a quiet line saying so, and a real button that brings it back.
  it('says a dismissed warning is off, with a button that brings it back', async () => {
    const { host, answered, button } = await render([], '2026-10-26T10:00:00Z');

    expect(host.querySelector('p-tag')).toBeNull();
    expect(host.textContent).toContain('orderTracking.duplicate.dismissed');
    expect(button('orderTracking.duplicate.compare')).toBeUndefined();
    const restore = button('orderTracking.duplicate.restore')!;
    expect(restore.classList).toContain('p-button');
    expect(restore.classList).toContain('p-button-outlined');
    expect(restore.classList).toContain('p-button-sm');
    expect(restore.classList).toContain('p-button-secondary');
    restore.click();
    expect(answered).toHaveBeenCalledWith(false);
  });

  it('draws nothing for an order with no duplicates that was never dismissed', async () => {
    const { host } = await render([]);

    expect(host.textContent!.trim()).toBe('');
  });

  it('holds both buttons while an answer is on its way', async () => {
    expect(
      (await render([other(1006, '2026-10-18T09:00:00Z')], null, true)).button(
        'orderTracking.duplicate.dismiss',
      )!.disabled,
    ).toBe(true);
    TestBed.resetTestingModule();
    expect(
      (await render([], '2026-10-26T10:00:00Z', true)).button('orderTracking.duplicate.restore')!
        .disabled,
    ).toBe(true);
  });

  // The drawer is busy for other reasons too — the order loading after a duplicate row is tapped: the buttons hold
  // then, but only the panel's own answer on its way turns a button's icon into the spinner.
  it('spins a button only while its own answer is on its way, not while the drawer is merely busy', async () => {
    const icon = (rendered: Awaited<ReturnType<typeof render>>, label: string) =>
      rendered.button(label)!.querySelector('i')!.className;
    const one = [other(1006, '2026-10-18T09:00:00Z')];

    const loading = await render(one, null, true, false);
    expect(loading.button('orderTracking.duplicate.dismiss')!.disabled).toBe(true);
    expect(icon(loading, 'orderTracking.duplicate.dismiss')).not.toContain('pi-spinner');
    TestBed.resetTestingModule();

    const dismissing = await render(one, null, true, true);
    expect(icon(dismissing, 'orderTracking.duplicate.dismiss')).toContain('pi-spinner');
    TestBed.resetTestingModule();

    const restoreLoading = await render([], '2026-10-26T10:00:00Z', true, false);
    expect(icon(restoreLoading, 'orderTracking.duplicate.restore')).not.toContain('pi-spinner');
    TestBed.resetTestingModule();

    const restoring = await render([], '2026-10-26T10:00:00Z', true, true);
    expect(icon(restoring, 'orderTracking.duplicate.restore')).toContain('pi-spinner');
  });
});
