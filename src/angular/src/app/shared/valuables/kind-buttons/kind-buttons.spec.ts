import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { ValuableKind } from '@core/api/models';
import { providePrimeNG } from 'primeng/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { KindButtons, type KindButton } from './kind-buttons';

/**
 * The grid both baskets are opened from. What is worth pinning is not the markup but the two things
 * a counter depends on: every kind offered gets a button, and pressing one says which.
 */
@Component({
  imports: [KindButtons],
  template: `<app-kind-buttons
    [options]="options()"
    [active]="active()"
    (picked)="picked.set($event)"
  />`,
})
class HostComponent {
  readonly options = signal<KindButton<ValuableKind>[]>([
    { value: 'GoldBar', label: 'Gram Altın', icon: 'ki-ingot text-tender-gold' },
    { value: 'ScrapGold', label: 'Hurda Altın', icon: 'pi-hammer text-tender-gold' },
    { value: 'Cash', label: 'Nakit', icon: 'pi-money-bill text-tender-cash' },
  ]);

  readonly active = signal<ValuableKind | null>(null);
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

  it('keeps three across on a phone — a fourth truncates "Sarrafiye" to "Sarra…"', () => {
    const grid: HTMLElement = fixture.nativeElement.querySelector('.grid');

    expect(grid.classList.contains('grid-cols-3')).toBe(true);
  });

  it('keeps the keyboard on the kind pressed as the grid folds into the strip', () => {
    // The pressed grid button leaves the page with the grid; focus fell to <body>, and the next Tab
    // started again from the top of the screen.
    buttons()[1].focus();
    host.active.set('ScrapGold');
    fixture.detectChanges();

    const focused = document.activeElement;
    expect(focused?.getAttribute('aria-label')).toBe('Hurda Altın');
    expect(focused?.closest('[data-strip]')).not.toBeNull();
  });

  it('says no kind is open while none is', () => {
    expect(buttons().every((b) => b.getAttribute('aria-pressed') === 'false')).toBe(true);
  });

  describe('with a tray open', () => {
    beforeEach(() => {
      host.active.set('ScrapGold');
      fixture.detectChanges();
    });

    it('folds into one row, so the tray under it stays on a phone screen', () => {
      // Three rows of 88 px tiles above the tray pushed it below the fold at 375×667.
      expect(fixture.nativeElement.querySelector('.grid')).toBeNull();

      const strip: HTMLElement = fixture.nativeElement.querySelector('[data-strip]');
      expect(strip.classList.contains('overflow-x-auto')).toBe(true);
      expect(buttons().map((b) => b.textContent?.trim())).toEqual([
        'Gram Altın',
        'Hurda Altın',
        'Nakit',
      ]);
    });

    describe('on a strip wider than the screen', () => {
      const scrollBy = vi.fn();
      const rectOf = Element.prototype.getBoundingClientRect;

      beforeEach(() => {
        // A 200 px strip whose open chip sits at 300–380 px, past its right edge — Havale on a phone.
        Element.prototype.scrollBy = scrollBy;
        Element.prototype.getBoundingClientRect = function (this: Element) {
          const [left, width] = this.hasAttribute('data-strip')
            ? [0, 200]
            : this.getAttribute('aria-pressed') === 'true'
              ? [300, 80]
              : [0, 0];

          return { left, width, right: left + width, top: 0, bottom: 40, height: 40 } as DOMRect;
        };
      });

      afterEach(() => {
        Element.prototype.getBoundingClientRect = rectOf;
        scrollBy.mockReset();
      });

      it('brings the open chip into the middle of the strip', () => {
        // Opened from the grid, the chip for the open tray started off-screen, and nothing on the
        // phone said which kind the tiles under it were.
        host.active.set('Cash');
        fixture.detectChanges();

        expect(scrollBy).toHaveBeenCalledWith({ left: 240 });
      });
    });

    it('marks the open kind as pressed, and only it', () => {
      expect(buttons().map((b) => b.getAttribute('aria-pressed'))).toEqual([
        'false',
        'true',
        'false',
      ]);
    });

    it('keeps the open kind pressable once it greys, so its tray can still be closed', () => {
      // The last çeyrek went into the basket from this very tray: the kind is empty now, but its
      // button is the tray's only way shut.
      host.options.update((options) =>
        options.map((option) =>
          option.value === 'ScrapGold' ? { ...option, disabled: true } : option,
        ),
      );
      fixture.detectChanges();

      expect(buttons()[1].disabled).toBe(false);
    });

    it('emits the open kind again when it is pressed — the caller closes the tray on it', () => {
      buttons()[1].click();
      fixture.detectChanges();

      expect(host.picked()).toBe('ScrapGold');
    });
  });
});
