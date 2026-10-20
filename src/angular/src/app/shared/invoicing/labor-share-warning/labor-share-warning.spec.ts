import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import {
  HIGH_LABOR_SHARE,
  isHighLaborShare,
  isLaborShare,
  ORDER_LABOR_SHARE,
} from '../labor-share';
import { LaborShareWarning } from './labor-share-warning';

@Component({
  imports: [LaborShareWarning],
  template: `<app-labor-share-warning [share]="share()" />`,
})
class HostComponent {
  readonly share = signal<number | null>(null);
}

describe('a workmanship share’s bounds', () => {
  it.each([
    [0.01, true],
    [20, true],
    [30, true],
    [30.01, false],
    [100, false],
    [0, false],
    [-5, false],
    [null, true],
  ])('takes %s: %s', (share, taken) => {
    expect(isLaborShare(share)).toBe(taken);
  });

  it.each([
    [null, false],
    [0.01, false],
    [HIGH_LABOR_SHARE, false], // "above 20": 20 itself is the usual share
    [20.01, true],
    [25, true],
    [30, true],
    [30.01, false], // refused by the form, which says so itself
    [150, false],
  ])('calls %s high: %s', (share, high) => {
    expect(isHighLaborShare(share)).toBe(high);
  });

  it.each([
    [0, true, false],
    [35, true, true], // past a fiş's ceiling, and still taken here: warned about, not refused
    [50, true, true],
    [50.01, false, false],
  ])("an online order's invoice takes %s: %s, and calls it high: %s", (share, taken, high) => {
    expect(isLaborShare(share, ORDER_LABOR_SHARE)).toBe(taken);
    expect(isHighLaborShare(share, ORDER_LABOR_SHARE)).toBe(high);
  });
});

describe('LaborShareWarning', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [providePrimeNG({}), provideTranslocoTesting()],
    }),
  );

  function render(share: number | null) {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.share.set(share);
    fixture.detectChanges();
    return fixture;
  }

  const warning = (fixture: ReturnType<typeof render>) =>
    (fixture.nativeElement as HTMLElement).querySelector('[data-testid="labor-share-high"]');

  it.each([null, 5, 20])('says nothing about %s', (share) => {
    expect(warning(render(share))).toBeNull();
  });

  it.each([20.5, 25, 30])('asks to check %s', (share) => {
    const message = warning(render(share));

    expect(message).not.toBeNull();
    expect(message?.textContent).toContain('invoicing.rule.laborShareHigh');
  });

  it('says nothing about a share the form refuses — its error says it', () => {
    expect(warning(render(35))).toBeNull();
  });

  it('follows the box as it is typed', () => {
    const fixture = render(10);
    expect(warning(fixture)).toBeNull();

    fixture.componentInstance.share.set(25);
    fixture.detectChanges();
    expect(warning(fixture)).not.toBeNull();

    fixture.componentInstance.share.set(15);
    fixture.detectChanges();
    expect(warning(fixture)).toBeNull();
  });
});
