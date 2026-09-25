import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { BasketLines, type BasketRow } from './basket-lines';

/**
 * What the seller needs from a basket the moment a tray tap lands: the line it landed on, lit, and —
 * where the list scrolls inside its own panel — brought into view.
 */
@Component({
  imports: [BasketLines],
  template: `<app-basket-lines [rows]="rows()" [reveal]="reveal()" />`,
})
class HostComponent {
  readonly rows = signal<readonly BasketRow[]>([]);
  readonly reveal = signal(false);
}

const row = (index: number, over: Partial<BasketRow> = {}): BasketRow => ({
  index,
  label: `Satır ${index}`,
  sublabel: null,
  quantity: '1 adet',
  rate: null,
  total: '₺100,00',
  cardNote: null,
  instalments: null,
  step: null,
  ...over,
});

describe('BasketLines', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;
  const scrolled = vi.fn();

  const lit = (): string[] =>
    Array.from<HTMLElement>(fixture.nativeElement.querySelectorAll('li[data-lit]')).map(
      (li) => li.dataset['row'] ?? '',
    );

  beforeEach(async () => {
    Element.prototype.scrollIntoView = scrolled;

    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({}), provideTranslocoTesting()],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    host.rows.set([row(0)]);
    fixture.detectChanges();
    await fixture.whenStable();
  });

  afterEach(() => scrolled.mockReset());

  it('lights nothing on the basket it opens with', () => {
    expect(lit()).toEqual([]);
  });

  it('lights the line a tap added', async () => {
    host.rows.set([row(0), row(1)]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(lit()).toEqual(['1']);
  });

  it('brings the lit line into view only where asked to', async () => {
    // On a phone the lines sit under the tray in the page itself, and scrolling the page would slide
    // the tiles out from under the thumb that is still tapping them.
    host.rows.set([row(0), row(1)]);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(scrolled).not.toHaveBeenCalled();

    host.reveal.set(true);
    host.rows.set([row(0), row(1, { quantity: '2 adet', total: '₺200,00' })]);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(scrolled).toHaveBeenCalledTimes(1);
    expect(scrolled.mock.contexts[0]).toBe(fixture.nativeElement.querySelector('li[data-row="1"]'));
  });
});
