import { TestBed } from '@angular/core/testing';
import type { DhlDoorGapDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { DhlDoorGap } from './dhl-door-gap';

const translations = {
  'orderTracking.dhl.gap.tag': 'Amount: ours {{ours}} · DHL {{dhl}}',
  'orderTracking.dhl.gap.hint': 'DHL took {{dhl}}, the orders expected {{ours}}',
};

async function render(gap: DhlDoorGapDto) {
  TestBed.configureTestingModule({
    providers: [providePrimeNG({}), provideTranslocoTesting(translations)],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DhlDoorGap);
  fixture.componentRef.setInput('gap', gap);
  fixture.detectChanges();
  const tag = (fixture.nativeElement as HTMLElement).querySelector('p-tag')!;
  return {
    text: tag.textContent?.replace(/\s+/g, ' ').trim(),
    hint: tag.getAttribute('title'),
    // The whole tag, whichever element PrimeNG puts its colour class on.
    className: tag.outerHTML,
  };
}

describe('DhlDoorGap', () => {
  it('names what the orders expected beside what DHL collected, and says it in full on hover', async () => {
    const tag = await render({ dhl: 0, orders: 1259 });

    expect(tag.text).toBe('Amount: ours ₺1,259 · DHL ₺0');
    expect(tag.hint).toBe('DHL took ₺0, the orders expected ₺1,259');
  });

  // The gap asks to be looked at, not to be acted on at once: amber, never the red of an order that is wrong.
  it('is an amber tag, not a red one', async () => {
    const tag = await render({ dhl: 1000, orders: 1200 });

    expect(tag.className).toContain('p-tag-warn');
    expect(tag.className).not.toContain('p-tag-danger');
  });
});
