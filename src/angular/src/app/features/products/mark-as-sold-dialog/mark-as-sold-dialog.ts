import { Component, DestroyRef, effect, inject, input, model, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { DisplayCurrency, ProductsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services/toast.helper';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputNumberModule } from 'primeng/inputnumber';
import { SelectButtonModule } from 'primeng/selectbutton';

@Component({
  selector: 'app-mark-as-sold-dialog',
  templateUrl: './mark-as-sold-dialog.html',
  imports: [
    DialogModule,
    ReactiveFormsModule,
    ButtonModule,
    InputNumberModule,
    SelectButtonModule,
    FloatLabelModule,
  ],
})
export class MarkAsSoldDialog {
  readonly visible = model<boolean>(false);
  readonly productId = input.required<number>();
  readonly defaultPrice = input<number>(0);
  readonly defaultCurrency = input<DisplayCurrency>('TRY');
  readonly saved = output<void>();

  private readonly client = inject(ProductsClient);
  private readonly toast = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder);
  protected readonly t = injectT();

  readonly saving = signal(false);

  readonly form = this.fb.group({
    salePrice: [null as number | null, [Validators.required, Validators.min(0.01)]],
    currencyCode: ['TRY' as DisplayCurrency, Validators.required],
  });

  protected readonly currencyOptions: { label: string; value: DisplayCurrency }[] = [
    { label: 'TRY ₺', value: 'TRY' },
    { label: 'USD $', value: 'USD' },
    { label: 'EUR €', value: 'EUR' },
  ];

  constructor() {
    effect(() => {
      if (this.visible()) {
        const defaultCurrency = this.defaultCurrency();
        this.form.reset({
          salePrice: this.defaultPrice() || null,
          currencyCode: defaultCurrency === 'None' ? 'TRY' : defaultCurrency,
        });
      }
    });
  }

  submit(): void {
    if (this.form.invalid || this.saving()) return;
    const value = this.form.getRawValue();
    this.saving.set(true);
    const id = this.productId();
    this.client
      .markAsSold(id, {
        id,
        salePrice: value.salePrice!,
        currencyCode: value.currencyCode as DisplayCurrency,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.visible.set(false);
          this.toast.success(this.t('productDetail.markAsSoldSuccess'));
          this.saved.emit();
        },
        error: () => this.saving.set(false),
      });
  }

  cancel(): void {
    this.visible.set(false);
  }
}
