import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { ValuableKind } from '@core/api/models';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { KindButtons, type KindButton } from './kind-buttons';

/**
 * The grid both baskets are opened from. What is worth pinning is not the markup but the two things
 * a counter depends on: every kind offered gets a button, and pressing one says which.
 */
@Component({
  imports: [KindButtons],
  template: `<app-kind-buttons [options]="options()" (picked)="picked.set($event)" />`,
})
class HostComponent {
  readonly options = signal<KindButton<ValuableKind>[]>([
    { value: 'GoldBar', label: 'Gram Altın', icon: 'ki-ingot text-tender-gold' },
    { value: 'ScrapGold', label: 'Hurda Altın', icon: 'pi-hammer text-tender-gold' },
    { value: 'Cash', label: 'Nakit', icon: 'pi-money-bill text-tender-cash' },
  ]);

  readonly picked = signal<ValuableKind | null>(null);
}

describe('KindButtons', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const buttons = (): HTMLButtonElement[] =>
    Array.from(fixture.nativeElement.querySelectorAll('button'));

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({})],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('offers one button per kind, labelled and named for a screen reader', () => {
    expect(buttons().map((b) => b.textContent?.trim())).toEqual([
      'Gram Altın',
      'Hurda Altın',
      'Nakit',
    ]);
    expect(buttons().map((b) => b.getAttribute('aria-label'))).toEqual([
      'Gram Altın',
      'Hurda Altın',
      'Nakit',
    ]);
  });

  it('emits the kind that was pressed, not its position', () => {
    buttons()[1].click();
    fixture.detectChanges();

    expect(host.picked()).toBe('ScrapGold');
  });

  it('wraps a long label instead of cutting it', () => {
    // A third of the row at 375 px is about 105 px, and a two-word label cut to fit — "Gümüş Kül…" —
    // leaves the seller guessing which button it is.
    const label: HTMLElement = fixture.nativeElement.querySelector('button span');

    expect(label.classList.contains('truncate')).toBe(false);
    expect(label.classList.contains('line-clamp-2')).toBe(true);
  });

  it('keeps three across at 375 px — a fourth truncates "Sarrafiye" to "Sarra…"', () => {
    const grid: HTMLElement = fixture.nativeElement.querySelector('.grid');

    expect(grid.classList.contains('grid-cols-3')).toBe(true);
    expect(grid.classList.contains('sm:grid-cols-4')).toBe(true);
  });
});
