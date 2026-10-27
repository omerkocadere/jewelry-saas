import type {
  CatalogFulfilment,
  CatalogVariant,
  LineField,
  OrderChannel,
  OrderKind,
  OrderPaymentMethod,
  OrderPaymentStatus,
  TrackedOrderLineDto,
  TrackedOrderStatus,
  VariantMappingDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import type { TagSeverity } from 'primeng/types/tag';

export const ORDER_STATUSES: readonly TrackedOrderStatus[] = [
  'Open',
  'Shipped',
  'Delivered',
  'Cancelled',
  'Returned',
];

export const ORDER_CHANNELS: readonly OrderChannel[] = ['WhatsApp', 'Web'];

export const ORDER_KINDS: readonly OrderKind[] = ['NewSale', 'ResendAfterReturn', 'Repair'];

export const PAYMENT_METHODS: readonly OrderPaymentMethod[] = [
  'CashOnDelivery',
  'CardOnDelivery',
  'CreditCard',
  'BankTransfer',
  'Other',
];

/** Whether a WhatsApp order's money is in — "havale bekleniyor", then "geldi". */
export const ORDER_PAYMENT_STATUSES: readonly OrderPaymentStatus[] = ['Awaiting', 'Received'];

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

/** A tag's colour by what the parcel's state asks of the shop: grey still here, blue on its way, green done. */
export const statusSeverity = (status: TrackedOrderStatus): TagSeverity =>
  (
    ({
      Open: 'secondary',
      Shipped: 'info',
      Delivered: 'success',
      Cancelled: 'danger',
      Returned: 'warn',
    }) satisfies Record<TrackedOrderStatus, TagSeverity>
  )[status];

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

/**
 * A piece's attributes that are set — figure, size, chain, plating, stone, design by the shop's column, then the web
 * shop's own options by their name — the one list the drawer shows and the comparison compares.
 */
export function setAttributes(
  line: TrackedOrderLineDto,
): ({ field: ChoiceField; value: string } | { name: string; value: string })[] {
  const columns = (
    [
      ['Figure', line.figure],
      ['Size', line.size],
      ['ChainType', line.chainType],
      ['Plating', line.plating],
      ['StoneStyle', line.stoneStyle],
      ['DesignTemplate', line.designTemplate],
    ] as const
  )
    .filter(([, value]) => !!value?.trim())
    .map(([field, value]) => ({ field, value: value! }));
  return [...columns, ...line.extraOptions.map(({ name, value }) => ({ name, value }))];
}

/** {@link setAttributes}, each with the label it is read under, one per line. */
export function lineAttributes(
  t: TranslateFn,
  line: TrackedOrderLineDto,
): { label: string; value: string }[] {
  return setAttributes(line).map((attribute) => ({
    label: 'field' in attribute ? t(`orderTracking.lineField.${attribute.field}`) : attribute.name,
    value: attribute.value,
  }));
}
