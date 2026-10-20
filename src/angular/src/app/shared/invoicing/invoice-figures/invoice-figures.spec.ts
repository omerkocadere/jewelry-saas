import { TestBed } from '@angular/core/testing';
import type { InvoiceFiguresDto, InvoiceLineDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { InvoiceFigures } from './invoice-figures';

const line = (over: Partial<InvoiceLineDto>): InvoiceLineDto => ({
  kind: 'Goods',
  name: 'Ring',
  amount: 100,
  vatPercent: 20,
  vat: 20,
  ...over,
});

/**
 * An online order's invoice: the metal exempt and 30 % of 2.520 workmanship, both lines named for the product the
 * way the server names them — the second "{product} işçiliği".
 */
const exempt: InvoiceFiguresDto = {
  scheme: 'GoldExempt',
  total: 2_520,
  laborSharePercent: 30,
  vatPercent: 20,
  vat: 126,
  lines: [
    line({ kind: 'Gold', name: 'Pendant', amount: 1_764, vatPercent: 0, vat: 0 }),
    line({ kind: 'Labor', name: 'Pendant işçiliği', amount: 630, vatPercent: 20, vat: 126 }),
  ],
};

describe('InvoiceFigures', () => {
  async function render(figures: InvoiceFiguresDto) {
    TestBed.configureTestingModule({
      providers: [
        providePrimeNG({}),
        // The words a row is built from, spelled out: what they print is what is under test.
        provideTranslocoTesting({
          'invoicing.line.Gold': 'Gold',
          'invoicing.line.Silver': 'Silver',
          'invoicing.line.Labor': 'Workmanship',
          'invoicing.laborShare': 'workmanship {{percent}}',
          'invoicing.share': 'share {{percent}}',
          'invoicing.netAmount': 'excl {{amount}}',
          'invoicing.vatLine': 'VAT {{rate}}: {{amount}}',
          'invoicing.vatAmount': 'VAT total {{amount}}',
        }),
      ],
    });
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(InvoiceFigures);
    fixture.componentRef.setInput('figures', figures);
    fixture.componentRef.setInput('currency', 'TRY');
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const text = (node: Element | undefined) =>
      node?.textContent?.replace(/\s+/g, ' ').trim() ?? '';
    const rows = [...el.querySelectorAll('tbody tr')].map((tr) => [...tr.children].map(text));
    const footer = [...(el.querySelector('tfoot tr')?.children ?? [])].map(text);

    return { rows, footer };
  }

  it('prints a row per line: its rate, its amount without VAT, its VAT and what it comes to', async () => {
    const { rows } = await render(exempt);

    expect(rows).toHaveLength(2);
    // Item · rate · without VAT · VAT · with VAT — the gross is the amount and its VAT, not a figure of the screen's own.
    expect(rows[1][1]).toBe('20%');
    expect(rows[1][2]).toMatch(/630[.,]00/);
    expect(rows[1][3]).toMatch(/126[.,]00/);
    expect(rows[1][4]).toMatch(/756[.,]00/);
    expect(rows[0][1]).toBe('0%');
    expect(rows[0][4]).toMatch(/1[.,]764[.,]00/);
  });

  it('closes the table: the footer holds the amount without VAT, the VAT and the total', async () => {
    const { footer } = await render(exempt);

    // Without VAT is the server's own figure: the total less the VAT.
    expect(footer[2]).toMatch(/2[.,]394[.,]00/);
    expect(footer[3]).toMatch(/126[.,]00/);
    expect(footer[4]).toMatch(/2[.,]520[.,]00/);
  });

  it('says under the name what the narrow table has no column for, rows and footer alike', async () => {
    const { rows, footer } = await render(exempt);

    expect(rows[1][0]).toMatch(/excl .*630[.,]00/);
    expect(rows[1][0]).toMatch(/VAT 20%: .*126[.,]00/);
    expect(rows[0][0]).toMatch(/VAT 0%: .*0[.,]00/);
    expect(footer[0]).toMatch(/excl .*2[.,]394[.,]00/);
    expect(footer[0]).toMatch(/VAT total .*126[.,]00/);
  });

  it('notes the share on the workmanship row of an exempt invoice, and says what it is of', async () => {
    const { rows } = await render(exempt);

    // The row is named for the product, so "workmanship" is in the note.
    expect(rows[1][0]).toContain('Pendant işçiliği (workmanship 30%)');
    expect(rows[0][0]).not.toContain('workmanship');
  });

  it('labels the share too where the row is already called workmanship — never a bare figure', async () => {
    const { rows } = await render({
      ...exempt,
      scheme: 'SilverSpecialBase',
      laborSharePercent: 20,
      lines: [
        line({ kind: 'Silver', amount: 80, vatPercent: 0, vat: 0 }),
        line({ kind: 'Labor', amount: 17, vat: 3 }),
      ],
    });

    expect(rows[0][0]).toContain('Silver');
    expect(rows[1][0]).toContain('Workmanship (share 20%)');
    expect(rows[1][0]).not.toContain('workmanship 20%');
  });

  it('names no share on a standard invoice, which has none', async () => {
    const { rows } = await render({
      scheme: 'Standard',
      total: 120,
      laborSharePercent: null,
      vatPercent: 20,
      vat: 20,
      lines: [line({ kind: 'Goods', name: 'Ring' })],
    });

    expect(rows[0][0]).toContain('Ring');
    expect(rows[0][0]).not.toMatch(/\(.*%\)/);
  });
});
