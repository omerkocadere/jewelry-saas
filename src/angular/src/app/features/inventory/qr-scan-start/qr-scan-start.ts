import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { InventoryStocksClient, Karat, StartQrScanCommand } from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { KARAT_OPTIONS } from '@features/products/product-list/product-helpers';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-qr-scan-start',
  imports: [
    ReactiveFormsModule,
    PageHeader,
    FieldErrors,
    ButtonModule,
    Card,
    SelectModule,
    TextareaModule,
  ],
  templateUrl: './qr-scan-start.html',
})
export class QrScanStart {
  private readonly api = inject(InventoryStocksClient);
  private readonly router = inject(Router);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly lookupData = inject(LookupData);
  protected readonly t = injectT();
  protected readonly submitting = signal(false);

  // Gold karats only (silver out of scope). Static enum — no API call, unlike categories.
  protected readonly goldKaratOptions = KARAT_OPTIONS.filter((k) => k.metalType === 'Gold');

  protected readonly form = this.fb.group({
    storeId: [null as number | null, Validators.required],
    // Optional scopes: null = all. Category and karat are independent — both may be set (intersection).
    categoryId: [null as number | null],
    purity: [null as Karat | null],
    notes: [null as string | null, Validators.maxLength(500)],
  });

  protected onStart(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const command: StartQrScanCommand = {
      storeId: this.form.value.storeId!,
      categoryId: this.form.value.categoryId ?? undefined,
      purity: this.form.value.purity ?? undefined,
      notes: this.form.value.notes ?? undefined,
    };

    this.submitting.set(true);
    this.api
      .startQrScan(command)
      .pipe(finalize(() => this.submitting.set(false)))
      .subscribe({
        next: (scanId) => this.router.navigate(['/inventory/qr-scan', scanId]),
      });
  }

  protected onCancel(): void {
    this.router.navigate(['/inventory']);
  }
}
