import { format } from 'date-fns';
import { FormControl } from '@angular/forms';

/**
 * Wraps a PrimeNG datepicker (selectionMode="range") so the bound FormControl
 * is updated only when the range is complete. Without this, every first-date
 * click would push a partial [Date, null] into the form and trigger the filter
 * pipeline.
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
    control.valueChanges.subscribe(v => {
      this.model = v;
    });
  }

  onSelect(): void {
    const r = this.model;
    if (Array.isArray(r) && r.length === 2 && r[1] != null) {
      this.control.setValue(r);
    }
  }

  onClose(): void {
    const r = this.model;
    const isPartial = Array.isArray(r) && (r.length < 2 || r[1] == null);
    if (isPartial) {
      this.model = this.control.value;
    }
  }

  onClear(): void {
    this.model = null;
    this.control.setValue(null);
  }

  /** Returns formatted { after, before } strings when the range is complete, otherwise undefined. */
  static formatPair(
    range: Date[] | null | undefined,
  ): { after: string; before: string } | undefined {
    if (Array.isArray(range) && range.length === 2 && range[1] != null) {
      return { after: format(range[0], 'yyyy-MM-dd'), before: format(range[1], 'yyyy-MM-dd') };
    }
    return undefined;
  }

  /** Writes after/before keys into an HttpParams-style record when the range is complete. */
  static applyToParams(
    params: Record<string, string | string[]>,
    range: Date[] | null | undefined,
    afterKey: string,
    beforeKey: string,
  ): void {
    const pair = DateRangeBinding.formatPair(range);
    if (pair) {
      params[afterKey] = pair.after;
      params[beforeKey] = pair.before;
    }
  }
}
