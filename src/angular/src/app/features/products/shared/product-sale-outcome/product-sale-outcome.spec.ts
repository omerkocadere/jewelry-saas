import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { ProductDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ProductSaleOutcome } from './product-sale-outcome';

/** A sold 14K ring, 2,00 g at 272 milyem, whose sale sealed 1,714 g of has altın. */
const RING = {
  id: 7,
  code: 'YUZ-0001',
  pricingMode: 'GramBased',
  metalType: 'Gold',
  purity: '14K',
  netWeight: 2,
  state: 'Sold',
  soldPrice: 12000,
  soldCurrencyCode: 'TRY',
  soldFineValue: 1.714,
  soldAt: '2026-09-15T10:00:00Z',
  soldByUserFullName: 'Ayşe Yılmaz',
  soldByUserIsDeleted: false,
} as unknown as ProductDto;

async function render(overrides: Partial<ProductDto>): Promise<string> {
  await TestBed.configureTestingModule({
    imports: [ProductSaleOutcome],
    providers: [
      provideRouter([]),
      providePrimeNG({}),
      provideTranslocoTesting({
        'fineUnit.PureGoldGram': 'has',
        'fineUnit.PureSilverGram': 'has gümüş',
        'productDetail.saleInfo': 'Satış Bilgisi',
        'productDetail.soldAt': 'Satış Tarihi',
        'productDetail.soldBy': 'Satan',
        'productDetail.soldFineValue': 'Satılan Has',
        'productDetail.soldPrice': 'Satış Fiyatı',
      }),
    ],
  }).compileComponents();
  // The pipes translate synchronously, so the units have to be loaded before the first render.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(ProductSaleOutcome);
  fixture.componentRef.setInput('product', { ...RING, ...overrides });
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  return (fixture.nativeElement as HTMLElement).textContent?.replace(/\s+/g, ' ') ?? '';
}

describe('ProductSaleOutcome', () => {
  it('prints the has the sale sealed, in the register of the piece own metal', async () => {
    const text = await render({});

    expect(text).toContain('Satılan Has');
    expect(text).toMatch(/1[.,]71 has\b/);
    expect(text).not.toContain('gümüş');
  });

  it('prints a silver piece in has gümüş and never as gold', async () => {
    // The register is the card's metal, exactly as the server reads it — no rate crosses between the
    // two, so a silver seal printed as has altın would be a figure the tenant never held.
    const text = await render({ metalType: 'Silver', purity: '925', soldFineValue: 41.8 });

    // "has gümüş", where the gold case above prints "has" and carries no "gümüş" at all — the two
    // together are what pin the register, since one is a prefix of the other.
    expect(text).toMatch(/41[.,]80 has gümüş/);
  });

  it('prints a dash when nothing sealed a has, never a nought', async () => {
    // A watch, a card missing its işçilik, a sale older than the seal, or a reader the server
    // withholds costs from. A 0,000 would state a figure no sale was ever at.
    const text = await render({ soldFineValue: null });

    expect(text).toContain('—');
    expect(text).not.toContain('0,000');
    expect(text).not.toContain('0.000');
  });
});
