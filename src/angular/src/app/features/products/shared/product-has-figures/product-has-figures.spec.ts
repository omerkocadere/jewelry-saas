import { TestBed } from '@angular/core/testing';
import type { ProductFineCostDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ProductHasFigures } from './product-has-figures';

async function render(figures: ProductFineCostDto | null, metal: number | null): Promise<string> {
  await TestBed.configureTestingModule({
    imports: [ProductHasFigures],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({
        'fineUnit.PureGoldGram': 'has',
        'fineUnit.PureSilverGram': 'has gümüş',
        'productDetail.costMetal.PureGoldGram': 'altın',
        'productDetail.costMetal.PureSilverGram': 'gümüş',
        'productDetail.hasCostWorkmanship': 'işçilik',
      }),
    ],
  }).compileComponents();
  // The pipes translate synchronously, so the units have to be loaded before the first render.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(ProductHasFigures);
  fixture.componentRef.setInput('figures', figures);
  fixture.componentRef.setInput('metal', metal);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  return (fixture.nativeElement as HTMLElement).textContent?.replace(/\s+/g, ' ') ?? '';
}

describe('ProductHasFigures', () => {
  it('prints a gold piece in has, with its gold and its labour', async () => {
    const text = await render({ unit: 'PureGoldGram', cost: 1.37, target: 1.781 }, 1.17);

    expect(text).toMatch(/1[.,]370 has\b/);
    expect(text).toMatch(/1[.,]170 altın \+ 0[.,]200 işçilik/);
    expect(text).toMatch(/0[.,]411 has\b/);
    expect(text).toMatch(/1[.,]781 has\b/);
    expect(text).not.toContain('gümüş');
  });

  it('prints a silver piece in has gümüş and never as gold', async () => {
    const text = await render({ unit: 'PureSilverGram', cost: 45, target: 49.5 }, 41.625);

    expect(text).toMatch(/45[.,]000 has gümüş/);
    expect(text).toMatch(/41[.,]625 gümüş \+ 3[.,]375 işçilik/);
    expect(text).toMatch(/49[.,]500 has gümüş/);
    expect(text).not.toContain('altın');
  });

  it('draws nothing without figures — withheld, or a fixed-cost piece', async () => {
    expect((await render(null, null)).trim()).toBe('');
  });
});
