import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { InventoryStocksClient, StartQrScanCommand } from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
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

  protected readonly form = this.fb.group({
    storeId: [null as number | null, Validators.required],
    // Optional scope: null = whole store, a value = only that category is counted.
    categoryId: [null as number | null],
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
