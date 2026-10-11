import type { TenantInvoicingDto } from '@core/api/models';

/** The ways of selling a tenant's PayFlex account has to number e-Arşiv invoices for. */
export interface SellingWays {
  readonly counter: boolean;
  readonly online: boolean;
}

/**
 * The ways the tenant sells, read from its plan: the counter's fişler and the online orders.
 *
 * <p>A tenant whose plan names neither has nothing to narrow by, so both are asked — an account with
 * neither e-Arşiv prefix is refused by the server, and which one to give is then the admin's call.</p>
 */
export function sellingWays(
  invoicing: Pick<TenantInvoicingDto, 'sellsAtCounter' | 'sellsOnline'>,
): SellingWays {
  const neither = !invoicing.sellsAtCounter && !invoicing.sellsOnline;
  return {
    counter: invoicing.sellsAtCounter || neither,
    online: invoicing.sellsOnline || neither,
  };
}
