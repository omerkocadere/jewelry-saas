import type { CounterpartyRole } from '@core/api/models';

/**
 * Whose card it is, as the screens say it: someone the shop sells to, or someone it buys its goods
 * from — a wholesaler or a workshop.
 *
 * <p>Both are one card with one account behind it, and the screens that read an account as an
 * account (the balance list, the statement) say "cari" for either. A screen that serves one kind is
 * named for that kind: a supplier is never listed under, added through or titled as a customer.</p>
 */
export type CardKind = 'customer' | 'supplier';

/** The roles a supplier's card can carry. */
export const SUPPLIER_ROLES = [
  'Wholesaler',
  'Workshop',
] as const satisfies readonly CounterpartyRole[];

export const CARD_ROLES = [
  'Customer',
  ...SUPPLIER_ROLES,
] as const satisfies readonly CounterpartyRole[];

export const cardKindOf = (role: CounterpartyRole): CardKind =>
  role === 'Customer' ? 'customer' : 'supplier';

/** The list a card of this kind is found in, and gone back to. */
export const listRouteOf = (kind: CardKind): string =>
  kind === 'supplier' ? '/suppliers' : '/customers';

/**
 * What each kind's screens call themselves — translation keys, so a template asks for
 * `t(wording().title)` and never decides between two words itself.
 */
export const CARD_WORDING = {
  customer: {
    title: 'customer.title',
    subtitle: 'customer.subtitle',
    add: 'customer.add',
    empty: 'customer.empty',
    allShown: 'customer.allShown',
    loadError: 'customer.loadError',
    deleted: 'customer.deleteSuccess',
    createTitle: 'customerForm.createTitle',
    editTitle: 'customerForm.editTitle',
    created: 'customerForm.createSuccess',
    updated: 'customerForm.updateSuccess',
    nameLabel: 'customer.fullName',
    typeLabel: 'customer.customerType',
  },
  supplier: {
    title: 'supplier.title',
    subtitle: 'supplier.subtitle',
    add: 'supplier.add',
    empty: 'supplier.empty',
    allShown: 'supplier.allShown',
    loadError: 'supplier.loadError',
    deleted: 'supplier.deleteSuccess',
    createTitle: 'supplier.createTitle',
    editTitle: 'supplier.editTitle',
    created: 'supplier.createSuccess',
    updated: 'supplier.updateSuccess',
    nameLabel: 'supplier.nameLabel',
    typeLabel: 'supplier.typeLabel',
  },
} as const satisfies Record<CardKind, Record<string, string>>;
