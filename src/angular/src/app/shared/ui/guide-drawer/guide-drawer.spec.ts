import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it } from 'vitest';
import { GuideDrawer } from './guide-drawer';

describe('GuideDrawer', () => {
  // Drawer, like Dialog, puts only its own `ariaCloseLabel` on the X — the `aria.close` locale entry
  // never reaches it — so the drawer's close button had no name until the input was bound.
  it('names the close button', async () => {
    await TestBed.configureTestingModule({
      imports: [GuideDrawer],
      providers: [providePrimeNG({}), provideRouter([]), provideTranslocoTesting()],
    }).compileComponents();

    const fixture = TestBed.createComponent(GuideDrawer);
    fixture.componentRef.setInput('key', 'vaultCount.guide');
    fixture.detectChanges();

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const close = document.body.querySelector('.p-drawer-close-button');
    expect(close?.getAttribute('aria-label')).toBe('common.close');
  });
});
