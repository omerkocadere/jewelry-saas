import { inject } from '@angular/core';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';

/** The customer as "Müşteriyi sil" needs them — a row of the list, or the drawer's record. */
export interface DeletableCustomer {
  id: number;
  name: string;
  allOrders: number;
}

/**
 * "Müşteriyi sil", for the customers page and the customer's drawer alike: asked first, then deleted. A record with an
 * order is not deleted — said at once, with the way out: a mistaken duplicate goes by merging it into the right
 * customer from "Düzenle". Called in an injection context.
 */
export function injectDeleteCustomer(): (
  customer: DeletableCustomer,
  onSuccess: () => void,
) => void {
  const api = inject(OrderTrackingService);
  const confirm = inject(ConfirmDialogHelper);
  const toast = inject(ToastHelper);
  const t = injectT();

  return (customer, onSuccess) => {
    if (customer.allOrders > 0) {
      toast.warn(t('orderTracking.customers.deleteBlocked', { count: customer.allOrders }));
      return;
    }
    confirm.confirmDelete(() => api.deleteWhatsAppCustomer(customer.id), {
      header: t('orderTracking.customers.delete'),
      message: t('orderTracking.customers.deleteMessage', { name: customer.name }),
      successMessage: t('orderTracking.customers.deleted'),
      acceptLabel: t('orderTracking.customers.delete'),
      onSuccess,
    });
  };
}
