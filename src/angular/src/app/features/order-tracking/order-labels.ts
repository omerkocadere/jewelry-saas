import type {
  CatalogFulfilment,
  CatalogVariant,
  LineField,
  OrderChannel,
  OrderKind,
  OrderPaymentMethod,
  TrackedOrderStatus,
  VariantMappingDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';

/** A tag's colour by what the parcel's state asks of the shop: grey still here, blue on its way, green done. */
type Severity = 'secondary' | 'info' | 'success' | 'warn' | 'danger';

export const ORDER_STATUSES: readonly TrackedOrderStatus[] = [
  'Open',
  'Shipped',
  'Delivered',
  'Cancelled',
  'Returned',
];

export const ORDER_CHANNELS: readonly OrderChannel[] = ['WhatsApp', 'Web'];

export const ORDER_KINDS: readonly OrderKind[] = ['NewSale', 'ResendAfterReturn'];

export const PAYMENT_METHODS: readonly OrderPaymentMethod[] = [
  'CashOnDelivery',
  'CardOnDelivery',
  'CreditCard',
  'BankTransfer',
  'Other',
];

export const FULFILMENTS: readonly CatalogFulfilment[] = ['Stock', 'Drawing'];

/** The line's columns a variant type can fill, in the order the shop's sheet has them. */
export const LINE_FIELDS: readonly LineField[] = [
  'Personalization',
  'Figure',
  'ChainType',
  'Size',
  'Plating',
  'StoneStyle',
  'DesignTemplate',
  'Ignored',
];

/** The columns a product's own variants offer a choice in — the personalization is always free text. */
export const CHOICE_FIELDS = [
  'Figure',
  'ChainType',
  'Size',
  'Plating',
  'StoneStyle',
  'DesignTemplate',
] as const satisfies readonly LineField[];

export type ChoiceField = (typeof CHOICE_FIELDS)[number];

export const statusSeverity = (status: TrackedOrderStatus): Severity =>
  (
    ({
      Open: 'secondary',
      Shipped: 'info',
      Delivered: 'success',
      Cancelled: 'danger',
      Returned: 'warn',
    }) satisfies Record<TrackedOrderStatus, Severity>
  )[status];

/** Options for a select, labelled from `orderTracking.{prefix}.{value}`. */
export function labelled<T extends string>(
  values: readonly T[],
  prefix: string,
  t: TranslateFn,
): { value: T; label: string }[] {
  return values.map((value) => ({ value, label: t(`orderTracking.${prefix}.${value}`) }));
}

/**
 * The values a product is sold in for one column: every variant type of it the shop files there — the
 * server's own rule (`TrackedOrderLineDrafts.Offered`), so the form offers exactly what it will accept.
 */
export function offered(
  variants: readonly CatalogVariant[],
  mappings: readonly VariantMappingDto[],
  field: LineField,
): string[] {
  const fieldOf = new Map(mappings.map((m) => [m.variantTypeName, m.field]));
  return [
    ...new Set(variants.filter((v) => fieldOf.get(v.name) === field).flatMap((v) => v.values)),
  ];
}
