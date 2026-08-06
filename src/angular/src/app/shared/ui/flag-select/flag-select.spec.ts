import { Component, computed, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { FlagOption } from '@shared/types';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { FlagSelect } from './flag-select';

/**
 * These pin the contract this component was extracted to hold in one place: the flag asset naming
 * (`tr` → `tr.png` + `tr@2x.png 2x`), the group's accessible name, and that a pick is reported to
 * the caller rather than applied here.
 *
 * **What is deliberately not asserted here:** the "a rejected save must not leave the group stuck"
 * rule from the class doc. SelectButton's pressed state does not track a one-way `[ngModel]` under
 * TestBed — `aria-pressed` never leaves its initial value, so a test written against it would pass
 * or fail for reasons that have nothing to do with the rule. It is verified in the browser instead:
 * force the save to 500, and the group returns to the persisted value *and* a second click still
 * issues a request. Asserting it here would mean encoding harness behaviour as if it were product
 * behaviour.
 */
type Currency = 'TRY' | 'USD' | 'EUR';

const OPTIONS: FlagOption<Currency>[] = [
  { label: '₺ TRY', value: 'TRY', flagCode: 'tr' },
  { label: '$ USD', value: 'USD', flagCode: 'us' },
  { label: '€ EUR', value: 'EUR', flagCode: 'de' },
];

@Component({
  imports: [FlagSelect],
  template: `
    <app-flag-select
      [options]="options"
      [value]="shown()"
      [pending]="pending()"
      label="Display currency"
      (valueChange)="onChange($event)"
    />
  `,
})
class HostComponent {
  readonly options = OPTIONS;
  /** What the server holds. Only a successful save moves it. */
  readonly saved = signal<Currency>('TRY');
  readonly pending = signal<Currency | null>(null);
  readonly shown = computed(() => this.pending() ?? this.saved());

  onChange(next: Currency): void {
    this.pending.set(next);
  }
}

describe('FlagSelect', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const segments = (): HTMLElement[] =>
    Array.from(fixture.nativeElement.querySelectorAll('[role="button"]'));

  const segmentFor = (label: string): HTMLElement => {
    const found = segments().find((s) => s.textContent?.includes(label));
    if (!found) throw new Error(`no segment for ${label}`);
    return found;
  };

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({})],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    await settle();
  });

  it('renders one segment per option, labelled', () => {
    expect(segments().map((s) => s.textContent?.trim())).toEqual(['₺ TRY', '$ USD', '€ EUR']);
  });

  it('resolves each flag to its asset and 2x variant', () => {
    const flags = Array.from(fixture.nativeElement.querySelectorAll('img')).map((img) => [
      (img as HTMLImageElement).getAttribute('src'),
      (img as HTMLImageElement).getAttribute('srcset'),
    ]);

    expect(flags).toEqual([
      ['assets/flags/tr.png', 'assets/flags/tr@2x.png 2x'],
      ['assets/flags/us.png', 'assets/flags/us@2x.png 2x'],
      ['assets/flags/de.png', 'assets/flags/de@2x.png 2x'],
    ]);
  });

  it('names the group, which SelectButton leaves unnamed on its own', () => {
    const named = fixture.nativeElement.querySelector('[aria-label="Display currency"]');

    expect(named).not.toBeNull();
  });

  it('reports the picked value to the caller instead of applying it', async () => {
    segmentFor('USD').click();
    await settle();

    expect(host.pending()).toBe('USD');
    // Not applied here — `saved` is the caller's to move, and only once the server agrees.
    expect(host.saved()).toBe('TRY');
  });

  it('swaps the flag for a spinner on the segment being saved', async () => {
    host.pending.set('USD');
    await settle();

    const usd = segmentFor('USD');
    expect(usd.querySelector('.pi-spin')).not.toBeNull();
    expect(usd.querySelector('img')).toBeNull();
    // The others keep their flags.
    expect(segmentFor('TRY').querySelector('img')).not.toBeNull();
  });
});
