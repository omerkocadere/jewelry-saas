import { FormControl } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { isCompleteRange } from './date-range';

/**
 * Wraps a PrimeNG datepicker (selectionMode="range") so the bound FormControl
 * is updated only when the range is complete. Without this, every first-date
 * click would push a partial [Date, null] into the form and trigger the filter
 * pipeline.
 *
 * **Reactive-forms only, and on its way out.** A Signal Forms screen binds `[formField]` straight to
 * the datepicker and drops incomplete ranges in its `criteria` computed instead — see
 * `completeRangeOnly` in `./date-range`, and `transfer-list` for the shape. This class goes with the
 * last `FormGroup` filter screen (`product-list`, `products-trash`).
 *
 * Must be constructed from an injection context (e.g. a component field initializer, as in every
 * current usage) — the FormControl subscription is torn down via `takeUntilDestroyed()` so it
 * doesn't outlive the host.
 *
 * Usage:
 *   readonly createdAt = new DateRangeBinding(this.filterForm.controls.createdAtRange);
 *
 *   <p-datepicker
 *     [(ngModel)]="createdAt.model"
 *     [ngModelOptions]="{ standalone: true }"
 *     selectionMode="range"
 *     (onSelect)="createdAt.onSelect()"
 *     (onClose)="createdAt.onClose()"
 *     (onClear)="createdAt.onClear()"
 *   />
 */
export class DateRangeBinding {
  model: Date[] | null;

  constructor(private readonly control: FormControl<Date[] | null>) {
    this.model = control.value;
    // Sync model when the FormControl is updated programmatically (e.g. form.reset() from
    // TableState). Without this, the datepicker keeps displaying the stale range after a reset
    // because [(ngModel)] binds to `model`, not directly to the FormControl.
    control.valueChanges.pipe(takeUntilDestroyed()).subscribe((v) => {
      this.model = v;
    });
  }

  onSelect(): void {
    if (isCompleteRange(this.model)) {
      this.control.setValue(this.model);
    }
  }

  onClose(): void {
    // Half-picked and abandoned — put the displayed range back to what the form still holds.
    if (this.model !== null && !isCompleteRange(this.model)) {
      this.model = this.control.value;
    }
  }

  onClear(): void {
    this.model = null;
    this.control.setValue(null);
  }
}
