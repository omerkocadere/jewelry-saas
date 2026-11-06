import { TestBed } from '@angular/core/testing';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { DhlMatchTable, type MatchRow } from './dhl-match-table';

const translations = {
  'orderTracking.dhl.sheet.column.pick': 'Select',
  'orderTracking.dhl.sheet.column.order': 'Order',
  'orderTracking.dhl.sheet.column.customer': 'Customer',
  'orderTracking.field.city': 'Province',
  'orderTracking.dhl.sheet.column.date': 'Date',
  'orderTracking.dhl.sheet.column.payment': 'Payment',
  'orderTracking.dhl.sheet.column.amount': 'Amount',
};

const row = (over: Partial<MatchRow<string>> = {}): MatchRow<string> => ({
  source: 'one',
  key: '1',
  checked: false,
  disabled: false,
  muted: false,
  numbers: '#2841',
  notes: [],
  name: { text: 'Aslı Yılmaz', hint: 'Name: Same', severity: 'success', icon: 'pi pi-check' },
  city: { text: 'İzmir', hint: 'Province: Same', severity: 'success', icon: 'pi pi-check' },
  date: '21 Eki',
  payment: 'Havale / EFT',
  amount: { text: '₺1,500', hint: 'Amount: Same', severity: 'success', icon: 'pi pi-check' },
  ...over,
});

async function render(rows: MatchRow<string>[]) {
  TestBed.configureTestingModule({
    providers: [providePrimeNG({}), provideTranslocoTesting(translations)],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent<DhlMatchTable<string>>(DhlMatchTable);
  fixture.componentRef.setInput('rows', rows);
  fixture.componentRef.setInput('label', 'Offers');
  const toggled = vi.fn();
  fixture.componentInstance.toggled.subscribe(toggled);
  fixture.detectChanges();
  const host = fixture.nativeElement as HTMLElement;
  return { host, toggled, body: () => [...host.querySelectorAll('tbody tr')] as HTMLElement[] };
}

describe('DhlMatchTable', () => {
  it('draws a header for each column and a row for each offer, the verdicts as tags', async () => {
    const { host, body } = await render([
      row(),
      row({ key: '2', source: 'two', numbers: '#2856' }),
    ]);

    expect([...host.querySelectorAll('thead th')].map((th) => th.textContent?.trim())).toEqual([
      'Select',
      'Order',
      'Customer',
      'Province',
      'Date',
      'Payment',
      'Amount',
    ]);
    expect(body()).toHaveLength(2);
    const cells = [...body()[0]!.querySelectorAll('td')].map((td) =>
      td.textContent?.replace(/\s+/g, ' ').trim(),
    );
    expect(cells).toEqual([
      '',
      '#2841',
      'Aslı Yılmaz',
      'İzmir',
      '21 Eki',
      'Havale / EFT',
      '₺1,500',
    ]);
    expect(body()[0]!.querySelectorAll('p-tag')).toHaveLength(3);
  });

  it('draws a cell that says nothing about DHL as plain text', async () => {
    const { body } = await render([row({ name: { text: 'Mehmet Kaya' } })]);

    const cells = body()[0]!.querySelectorAll('td');
    expect(cells[2]!.querySelector('p-tag')).toBeNull();
    expect(cells[2]!.textContent?.trim()).toBe('Mehmet Kaya');
  });

  it('ticks from anywhere on the row, and hands back what the row stands for', async () => {
    const { body, toggled } = await render([row({ source: 'one' })]);

    body()[0]!.querySelectorAll('td')[4]!.click();

    expect(toggled).toHaveBeenCalledExactlyOnceWith('one');
  });

  it('ticks once, not twice, from its checkbox', async () => {
    const { body, toggled, host } = await render([row({ source: 'one' })]);

    (host.querySelector('tbody input[type="checkbox"]') as HTMLInputElement).click();

    expect(toggled).toHaveBeenCalledExactlyOnceWith('one');
    expect(body()).toHaveLength(1);
  });

  it('does not tick a row that is held', async () => {
    const { body, toggled } = await render([row({ disabled: true, muted: true })]);

    body()[0]!.querySelectorAll('td')[1]!.click();

    expect(toggled).not.toHaveBeenCalled();
    expect(body()[0]!.classList).toContain('opacity-60');
  });

  it('marks a ticked row and writes its notes under the number, the warning in its colour', async () => {
    const { body } = await render([
      row({
        checked: true,
        notes: [
          { text: 'Open', warn: false },
          { text: 'Has another parcel', warn: true },
        ],
      }),
    ]);

    expect(body()[0]!.classList).toContain('bg-highlight');
    // The number is the cell's first line; the notes follow it.
    const [number, ...notes] = [
      ...body()[0]!.querySelectorAll('td')[1]!.querySelectorAll(':scope > div'),
    ];
    expect(number!.textContent?.trim()).toBe('#2841');
    expect(notes.map((n) => n.textContent?.trim())).toEqual(['Open', 'Has another parcel']);
    expect(notes[0]!.classList).toContain('text-muted-color');
    expect(notes[1]!.classList).toContain('text-accent-warn');
  });
});
