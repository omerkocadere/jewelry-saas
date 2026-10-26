import { registerLocaleData } from '@angular/common';
import localeTr from '@angular/common/locales/tr';
import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import type { ApexOptions, ApexYAxis } from 'apexcharts';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it } from 'vitest';
import { ChartCard, type SingleSeriesConfig } from './chart-card';

registerLocaleData(localeTr, 'tr-TR');

/** The options a config turns into — read before anything is drawn, so no ApexCharts is loaded. */
function optionsOf(config: SingleSeriesConfig): ApexOptions {
  TestBed.configureTestingModule({
    providers: [provideTranslocoTesting(), providePrimeNG(), { provide: LOCALE_ID, useValue: 'tr-TR' }],
  });
  const fixture = TestBed.createComponent(ChartCard);
  fixture.componentRef.setInput('config', config);

  return (fixture.componentInstance as unknown as { options: () => ApexOptions }).options();
}

const cities: SingleSeriesConfig = {
  title: 'İller',
  type: 'bar',
  data: [
    { label: 'İstanbul', value: 1218 },
    { label: 'Ankara', value: 86 },
  ],
};

describe('ChartCard, a horizontal bar', () => {
  it('lays the bars sideways, the names down the side', () => {
    const options = optionsOf({ ...cities, horizontal: true });

    expect(options.plotOptions?.bar?.horizontal).toBe(true);
    expect(options.xaxis?.categories).toEqual(['İstanbul', 'Ankara']);
  });

  it('formats the values on the bottom axis and leaves the names alone', () => {
    const options = optionsOf({ ...cities, horizontal: true });
    const values = options.xaxis?.labels?.formatter as (value: string) => string;
    const yaxis = options.yaxis as ApexYAxis;

    expect(values('1218')).toBe('1.218');
    expect(yaxis.labels?.formatter).toBeUndefined();
  });

  it('keeps the value axis to a few ticks, so a phone does not run them together', () => {
    expect(optionsOf({ ...cities, horizontal: true }).xaxis?.tickAmount).toBe(4);
  });

  it('stays an upright column without the option', () => {
    const options = optionsOf(cities);

    expect(options.plotOptions?.bar?.horizontal).toBeFalsy();
    expect((options.yaxis as ApexYAxis).labels?.formatter?.(1218)).toBe('1.218');
  });
});
