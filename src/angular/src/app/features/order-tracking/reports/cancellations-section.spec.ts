import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { OrderTrackingReportDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it } from 'vitest';
import { CancellationsSection } from './cancellations-section';

const report = (cancelReasons: { reason: string; orders: number }[]) =>
  ({ cancelReasons }) as unknown as OrderTrackingReportDto;

function render(data: OrderTrackingReportDto) {
  TestBed.configureTestingModule({
    imports: [CancellationsSection],
    providers: [provideRouter([]), provideTranslocoTesting(), providePrimeNG({})],
  });
  const fixture = TestBed.createComponent(CancellationsSection);
  fixture.componentRef.setInput('report', data);
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

describe('CancellationsSection', () => {
  // The rows come as the server counted them — the most first — and each is that reason's orders in the list.
  it('lists each reason with its orders and its share, as a link to those orders in the list', () => {
    const root = render(
      report([
        { reason: 'Ödeme gelmedi', orders: 3 },
        { reason: 'ikas\'ta iptal edildi', orders: 1 },
      ]),
    );

    const links = [...root.querySelectorAll('a')];
    expect(links.map((a) => a.textContent?.trim())).toEqual(['Ödeme gelmedi', 'ikas\'ta iptal edildi']);
    expect(links[0]!.getAttribute('href')).toContain('why=%C3%96deme%20gelmedi');

    const cells = [...root.querySelectorAll('tbody tr')].map((row) =>
      [...row.querySelectorAll('td')].map((cell) => cell.textContent?.trim()),
    );
    expect(cells[0]!.slice(1)).toEqual(['3', '75%']);
    expect(cells[1]!.slice(1)).toEqual(['1', '25%']);
  });

  it('says so when nothing was cancelled, instead of drawing an empty table', () => {
    const root = render(report([]));

    expect(root.querySelector('table')).toBeNull();
    expect(root.textContent).toContain('orderTracking.reports.cancellations.empty');
  });
});
