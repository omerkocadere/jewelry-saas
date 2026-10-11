import { TestBed } from '@angular/core/testing';
import { maxError, minError } from '@angular/forms/signals';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { injectBoundRefusal } from './bound-refusal';
import { ValidationMessage } from './validation-message';

/** The helper as a component holds it, over three sentences a spec can read back. */
async function refusal() {
  TestBed.configureTestingModule({
    providers: [
      provideTranslocoTesting({
        'validation.min': '{{field}} >= {{min}}',
        'validation.max': '{{field}} <= {{max}}',
        'validation.required': '{{field}} is required',
      }),
    ],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  return TestBed.runInInjectionContext(injectBoundRefusal);
}

const copies = () => 'Copies';

describe('injectBoundRefusal', () => {
  it('says the least for a figure under it, and the most for one over it', async () => {
    const refusalOf = await refusal();

    expect(refusalOf(0, { least: 1, most: 5 }, copies)).toBe('Copies >= 1');
    expect(refusalOf(50, { least: 1, most: 5 }, copies)).toBe('Copies <= 5');
  });

  it('takes the bounds themselves, and everything between them', async () => {
    const refusalOf = await refusal();

    expect(refusalOf(1, { least: 1, most: 5 }, copies)).toBeNull();
    expect(refusalOf(3, { least: 1, most: 5 }, copies)).toBeNull();
    expect(refusalOf(5, { least: 1, most: 5 }, copies)).toBeNull();
  });

  it('holds a figure to the one bound it is given', async () => {
    const refusalOf = await refusal();

    expect(refusalOf(1_000_000, { least: 1 }, copies)).toBeNull();
    expect(refusalOf(0, { most: 99.99 }, copies)).toBeNull();
    expect(refusalOf(150, { most: 99.99 }, copies)).toBe('Copies <= 99.99');
  });

  it('says nothing over an empty box, which is not a figure out of bounds', async () => {
    const refusalOf = await refusal();

    expect(refusalOf(null, { least: 1, most: 5 }, copies)).toBeNull();
  });

  it('refuses an empty box where the figure is required, as a form’s `required` does', async () => {
    const refusalOf = await refusal();

    expect(refusalOf(null, { least: 1, required: true }, copies)).toBe('Copies is required');
    // Required says nothing about a figure that is there.
    expect(refusalOf(3, { least: 1, required: true }, copies)).toBeNull();
  });

  it('is the sentence a form’s own rule says, the bound printed as the locale writes a number', async () => {
    const refusalOf = await refusal();
    const validation = TestBed.inject(ValidationMessage);

    expect(refusalOf(0, { least: 1_234.5 }, copies)).toBe('Copies >= 1,234.5');
    expect(refusalOf(0, { least: 1_234.5 }, copies)).toBe(
      validation.resolve(minError(1_234.5), 'Copies'),
    );
    expect(refusalOf(9, { most: 5 }, copies)).toBe(validation.resolve(maxError(5), 'Copies'));
  });

  it('asks for the box’s name only where it has something to say', async () => {
    const refusalOf = await refusal();
    const label = vi.fn(copies);

    refusalOf(3, { least: 1, most: 5 }, label);
    refusalOf(null, { least: 1, most: 5 }, label);
    expect(label).not.toHaveBeenCalled();

    refusalOf(9, { least: 1, most: 5 }, label);
    expect(label).toHaveBeenCalledOnce();
  });
});
