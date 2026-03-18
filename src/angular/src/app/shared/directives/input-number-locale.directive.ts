import { Directive, inject, LOCALE_ID } from '@angular/core';
import { InputNumber } from 'primeng/inputnumber';

/**
 * Automatically sets the `locale` of `p-inputNumber` to Angular's `LOCALE_ID`
 * when no explicit `[locale]` binding is present on the element.
 *
 * PrimeNG InputNumber does not read Angular's `LOCALE_ID` on its own — it falls
 * back to `navigator.language` when `locale` is undefined, which can differ from
 * the application's active locale (e.g., showing "." instead of "," for tr-TR).
 *
 * This directive is applied via the same selector as `InputNumber` and runs its
 * constructor before `ngOnInit` fires on the InputNumber instance, so the locale
 * is in place before `constructParser()` builds the `Intl.NumberFormat`.
 *
 * Usage: add `InputNumberLocaleDirective` to the component's `imports` array —
 * no template changes required.
 */
@Directive({
  // eslint-disable-next-line @angular-eslint/directive-selector
  selector: 'p-inputNumber, p-inputnumber, p-input-number',
  standalone: true,
})
export class InputNumberLocaleDirective {
  constructor() {
    const locale = inject(LOCALE_ID);
    const inputNumber = inject(InputNumber, { self: true });

    // At construction time @Input() values have NOT yet been set by Angular —
    // ngOnChanges hasn't fired. So inputNumber.locale is always undefined here
    // and we unconditionally write the app locale as the default.
    //
    // If an explicit [locale]="..." binding exists in the template, Angular
    // will override our value via ngOnChanges BEFORE ngOnInit fires
    // (where InputNumber calls constructParser() → new Intl.NumberFormat()).
    // So explicit bindings are always respected and this directive acts purely
    // as a fallback.
    inputNumber.locale = locale;
  }
}
