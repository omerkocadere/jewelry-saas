import { Component, input, model, output, viewChild } from '@angular/core';
import type { WhatsAppCustomerDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { AppDialog } from '@shared/ui';
import { CustomerForm } from './customer-form';

/**
 * "Yeni müşteri" / "Müşteriyi düzenle" from the customers page: the customer form in a dialog — a short, focused task
 * over the list. The form is made anew each time the dialog opens, so a second "Yeni müşteri" starts empty.
 */
@Component({
  selector: 'app-customer-dialog',
  imports: [AppDialog, CustomerForm],
  template: `
    <app-dialog
      [(visible)]="visible"
      [title]="t(customer() ? 'orderTracking.customers.edit' : 'orderTracking.customers.add')"
      icon="pi-user"
      [busy]="form()?.busy() ?? false"
      width="max-w-lg"
      submitFor="customerDialogForm"
      [submitLabel]="t('common.save')"
      [submitDisabled]="!!form()?.clash()"
    >
      @if (visible()) {
        <app-customer-form
          class="mt-2 block"
          formId="customerDialogForm"
          [customer]="customer()"
          (saved)="done($event)"
          (openExisting)="openExisting.emit($event)"
        />
      }
    </app-dialog>
  `,
})
export class CustomerDialog {
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The customer being edited; none adds one. */
  readonly customer = input<WhatsAppCustomerDto | null>(null);
  readonly saved = output<number>();
  /** A new customer typed as one already recorded: the page opens that one instead. */
  readonly openExisting = output<number>();

  protected readonly form = viewChild(CustomerForm);

  protected done(id: number): void {
    this.visible.set(false);
    this.saved.emit(id);
  }
}
