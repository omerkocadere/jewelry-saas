import { registerLocaleData } from '@angular/common';
import localeTr from '@angular/common/locales/tr';
import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { maxError, maxLengthError, minError, type ValidationError } from '@angular/forms/signals';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ValidationMessage } from './validation-message';

// As `app.config.ts` registers it: the test environment knows `en-US` alone.
registerLocaleData(localeTr, 'tr-TR');

/**
 * What a message says about a number: the bound a refused figure is held against.
 *
 * <p>The rule pinned here: <b>a bound is printed the way the app's locale prints a number</b>, with
 * the decimals it has — none forced, none lost. It used to be interpolated raw, so "Birim fiyat en az
 * 19109.82 olmalıdır" sat under a line that read "₺19.109,82".</p>
 */
describe('ValidationMessage', () => {
  /** The service, in an app whose locale is `locale`. The sentences are this spec's own. */
  async function messagesIn(locale: string): Promise<ValidationMessage> {
    TestBed.configureTestingModule({
      providers: [
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
          'validation.maxLength': '{{field}} <= {{maxLength}} characters',
          'validation.exceedsVaultStock': 'only {{available}}',
        }),
        { provide: LOCALE_ID, useValue: locale },
      ],
    });

    // A message is translated as it is asked for, so its sentence has to be loaded first.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    return TestBed.inject(ValidationMessage);
  }

  it.each([
    ['tr-TR', 0.01, 'Birim fiyat >= 0,01'],
    ['tr-TR', 19_109.82, 'Birim fiyat >= 19.109,82'],
    ['en-US', 0.01, 'Birim fiyat >= 0.01'],
    ['en-US', 19_109.82, 'Birim fiyat >= 19,109.82'],
  ])('in %s, prints a least of %s as the locale writes it', async (locale, bound, sentence) => {
    const messages = await messagesIn(locale);

    expect(messages.resolve(minError(bound), 'Birim fiyat')).toBe(sentence);
  });

  it.each([
    ['tr-TR', 'Tutar <= 9.999.999,99'],
    ['en-US', 'Tutar <= 9,999,999.99'],
  ])('in %s, prints a most the same way', async (locale, sentence) => {
    const messages = await messagesIn(locale);

    expect(messages.resolve(maxError(9_999_999.99), 'Tutar')).toBe(sentence);
  });

  it('forces no decimals on a whole bound', async () => {
    // A commission's ceiling, a length: "100", never "100,00".
    const messages = await messagesIn('tr-TR');

    expect(messages.resolve(maxError(100), 'Oran')).toBe('Oran <= 100');
    expect(messages.resolve(maxLengthError(2_000), 'Not')).toBe('Not <= 2.000 characters');
  });

  it('loses none of the decimals a bound has', async () => {
    // A kur is kept to four places: a lira on a dollar fiş is 0,0243, and "0,02" is another rate.
    const messages = await messagesIn('tr-TR');

    expect(messages.resolve(minError(0.0243), 'Kur')).toBe('Kur >= 0,0243');
  });

  it('leaves a bound that is not a number exactly as it was handed over', async () => {
    // What a caller has already spelled — a quantity with its unit, by the valuable namer — is its
    // own to spell. A string of digits is not read as a number either.
    const messages = await messagesIn('tr-TR');

    expect(
      messages.resolve({ kind: 'exceedsVaultStock', available: '12.50 gr' } as ValidationError),
    ).toBe('only 12.50 gr');
    expect(
      messages.resolve({ kind: 'min', min: '19109.82' } as ValidationError, 'Birim fiyat'),
    ).toBe('Birim fiyat >= 19109.82');
  });
});
