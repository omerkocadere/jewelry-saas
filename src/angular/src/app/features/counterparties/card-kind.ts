import type {
  CounterpartyBalanceFilter,
  CounterpartyRole,
  CounterpartyType,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { labelledOptions } from '@shared/utils/labelled-options';

/**
 * Whose card it is, as the screens say it: someone the tenant sells to, or someone it buys its goods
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
    createTitle: 'customer.createTitle',
    editTitle: 'customer.editTitle',
    created: 'customer.createSuccess',
    updated: 'customer.updateSuccess',
    nameLabel: 'counterparty.fullName',
    typeLabel: 'customer.typeLabel',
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

// ── The card screens' pickers ──────────────────────────────────────────────
// The address book, the current accounts and the card's own form each offer some of these three
// choices, and each wrote its list out by hand — the roles three times, once re-typing CARD_ROLES.
// Here each list and its key prefix is spelled once, so the same choice reads the same, in the same
// order, on every screen a seller moves between. `t` is the caller's own, as `labelledOptions` asks.

/** A person or a company. */
const CARD_TYPES = ['Individual', 'Corporate'] as const satisfies readonly CounterpartyType[];

/**
 * The three ways a list is narrowed by what its cards owe. "All of them" is not a fourth: it is the
 * select left empty.
 */
const BALANCE_STATES = [
  'Debtor',
  'Creditor',
  'Settled',
] as const satisfies readonly CounterpartyBalanceFilter[];

/**
 * Which roles to offer is the caller's to say: every one where any card may be meant, the
 * {@link SUPPLIER_ROLES} where only a supplier can be.
 */
export const cardRoleOptions = (t: TranslateFn, roles: readonly CounterpartyRole[] = CARD_ROLES) =>
  labelledOptions(t, roles, 'counterparty.role');

export const cardTypeOptions = (t: TranslateFn) =>
  labelledOptions(t, CARD_TYPES, 'counterparty.type');

export const balanceStateOptions = (t: TranslateFn) =>
  labelledOptions(t, BALANCE_STATES, 'counterparty.balanceState');
