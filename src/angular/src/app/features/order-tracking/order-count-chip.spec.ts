import { TestBed } from '@angular/core/testing';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it, vi } from 'vitest';
import { OrderCountChip } from './order-count-chip';

function render(inputs: { count: number; on: boolean }) {
  TestBed.configureTestingModule({ providers: [providePrimeNG({})] });
  const fixture = TestBed.createComponent(OrderCountChip);
  fixture.componentRef.setInput('count', inputs.count);
  fixture.componentRef.setInput('on', inputs.on);
  fixture.componentRef.setInput('label', '3 sipariş çakışıyor');
  fixture.componentRef.setInput('icon', 'pi pi-exclamation-triangle');
  fixture.componentRef.setInput('severity', 'danger');
  fixture.componentRef.setInput('testId', 'chip');
  const pressed = vi.fn();
  fixture.componentInstance.pressed.subscribe(pressed);
  fixture.detectChanges();
  const button = () => fixture.nativeElement.querySelector('button') as HTMLButtonElement | null;
  return { fixture, button, pressed };
}

describe('OrderCountChip', () => {
  // Nothing to count and not pressed: no chip, and the host takes no room in the row.
  it('draws nothing while there is nothing to count and it is not pressed', () => {
    const { fixture, button } = render({ count: 0, on: false });

    expect(button()).toBeNull();
    expect(fixture.nativeElement.classList.contains('contents')).toBe(true);
  });

  // Not pressed: outlined, no ✕ — it offers to open those orders.
  it('is outlined with no ✕ while the list does not show those orders', () => {
    const { button } = render({ count: 3, on: false });

    expect(button()?.textContent).toContain('3 sipariş çakışıyor');
    expect(button()?.classList.contains('p-button-outlined')).toBe(true);
    expect(button()?.querySelector('.pi-times')).toBeNull();
    expect(button()?.getAttribute('aria-pressed')).toBe('false');
  });

  // Pressed: it stays, filled, with a ✕ — even with no count left, so there is always a way to let go.
  it('stays filled, with a ✕, while the list shows those orders — whatever the count', () => {
    const { button } = render({ count: 0, on: true });

    expect(button()).not.toBeNull();
    expect(button()?.classList.contains('p-button-outlined')).toBe(false);
    expect(button()?.querySelector('.pi-times')).not.toBeNull();
    expect(button()?.getAttribute('aria-pressed')).toBe('true');
  });

  it('says it was pressed, and decides nothing else', () => {
    const { button, pressed } = render({ count: 3, on: false });

    button()!.click();

    expect(pressed).toHaveBeenCalledTimes(1);
  });

  it('carries the test id on its button', () => {
    const { button } = render({ count: 1, on: false });

    expect(button()?.getAttribute('data-testid')).toBe('chip');
  });
});
