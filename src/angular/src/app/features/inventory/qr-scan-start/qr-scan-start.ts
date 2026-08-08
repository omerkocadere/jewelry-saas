import { Component, inject, signal } from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { InventoryStocksService } from '@core/api/inventory-stocks/inventory-stocks.service';
import type { Karat, StartQrScanCommand } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { PageHeader } from '@shared/ui';
import { KARAT_OPTIONS } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { tap } from 'rxjs';

@Component({
  selector: 'app-qr-scan-start',
  imports: [SIGNAL_FORM, PageHeader, ButtonDirective, Card, Select, Textarea],
  templateUrl: './qr-scan-start.html',
})
export class QrScanStart {
  private readonly api = inject(InventoryStocksService);
  private readonly router = inject(Router);
  protected readonly lookupData = inject(LookupData);
  protected readonly t = injectT();

  // Gold karats only (silver out of scope). Static enum — no API call, unlike categories.
  protected readonly goldKaratOptions = KARAT_OPTIONS.filter((k) => k.metalType === 'Gold');

  private readonly scan = signal({
    storeId: null as number | null,
    // Optional scopes: null = all. Category and karat are independent — both may be set (intersection).
    categoryId: null as number | null,
    purity: null as Karat | null,
    notes: '',
  });

  protected readonly startForm = form(
    this.scan,
    (path) => {
      requiredWhenTouched(path.storeId);

      // The one rule in `StartQrScanCommandValidator` a dropdown cannot already satisfy — the other
      // three are `GreaterThan(0)` on ids and a gold-only check the karat list enforces by omission.
      maxLength(path.notes, 500);
    },
    {
      submission: {
        action: async (field) => {
          const { storeId, categoryId, purity, notes } = this.scan();

          const command: StartQrScanCommand = {
            // Non-null by validation — `submit()` touches the tree before it reads validity.
            storeId: storeId!,
            categoryId,
            purity,
            notes: notes || null,
          };

          // `submitToApi` drops the response body, and the body is the new session's id.
          let scanId: number | undefined;

          const failure = await submitToApi(field, (o) =>
            this.api.startQrScan(command, o).pipe(
              tap((id) => {
                scanId = id;
              }),
            ),
          );
          if (failure) return failure;

          // The session exists from here on, and a retry could only come back "this store already
          // has an active scan". `FormRoot.onSubmit` calls `submit()` without a catch, so an
          // escaping rejection would leave the user on a re-enabled form with no message at all.
          try {
            await this.router.navigate(['/inventory/qr-scan', scanId]);
            return undefined;
          } catch {
            return { kind: 'server', message: this.t('inventory.scan.qr.genericError') };
          }
        },
      },
    },
  );

  protected onCancel(): void {
    this.router.navigate(['/inventory']);
  }
}
