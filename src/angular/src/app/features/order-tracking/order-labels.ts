import type {
  CallFilter,
  CarrierStep,
  CatalogFulfilment,
  CatalogVariant,
  LineField,
  OrderChannel,
  OrderKind,
  OrderPaymentMethod,
  OrderPaymentStatus,
  StageColor,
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

/** The list's "Arama" choices, in the order the dropdown offers them: the calls to make, then the calls made. */
export const CALL_FILTERS: readonly CallFilter[] = ['Planned', 'Due', 'Called'];

export const FULFILMENTS: readonly CatalogFulfilment[] = ['Stock', 'Drawing'];

/** The line's columns a variant type can fill, in the order the tenant's sheet has them. */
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

/** A tag's colour by what the parcel's state asks of the tenant: grey still here, blue on its way, green done. */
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
 * The colour of the tag an order wears when it is not a plain sale: a repair is orange, work still owed; a resend after a
 * return is grey, the sale taken again. A new sale wears no tag, so its entry is never drawn.
 */
export const kindSeverity = (kind: OrderKind): TagSeverity =>
  (
    ({
      NewSale: 'secondary',
      ResendAfterReturn: 'secondary',
      Repair: 'warn',
    }) satisfies Record<OrderKind, TagSeverity>
  )[kind];

/**
 * The tag colours of the two marks on an order that are not the parcel's state: "Güncellendi" (the order changed after
 * it was taken) and "2. sipariş" (the customer has ordered before).
 *
 * <p>PrimeNG's six severities are all spoken for here — grey still here, blue on its way, green delivered, red
 * cancelled, orange returned or waiting on something — so a mark given one reads as a state it is not: both sat in
 * `info`, the blue of "Kargoda", and a row said three different things in one colour. These two are labels, not states,
 * which is what the design system's `category` hues are for. Teal and fuchsia keep clear of the blue, green, red and
 * orange the states wear.</p>
 *
 * <p>One table, so "Güncellendi" is the same colour in the list and in the order's drawer. Whole class names: a
 * fragment assembled at the call site never reaches the production stylesheet.</p>
 */
export const ORDER_MARK_PT = {
  updated: { root: { class: 'bg-category-fuchsia-surface text-category-fuchsia' } },
  repeatCustomer: { root: { class: 'bg-category-teal-surface text-category-teal' } },
} as const;

/** How a tag is drawn: a PrimeNG severity, or — for a hue the severities do not have — the design system's category pair. */
interface StageTagLook {
  readonly severity?: TagSeverity;
  readonly pt?: { readonly root: { readonly class: string } };
}

/**
 * The colours a tenant may give a production stage's tag, in the order the picker offers them: the five severities,
 * then the design system's category hues. A stage is a label the tenant names, not a state, so the hues are what it
 * has to choose from; the severities stay because "Orange" and "Green" are what every stage wore before it could choose.
 *
 * <p>Whole class names, as {@link ORDER_MARK_PT}: a fragment assembled at the call site never reaches the production
 * stylesheet. Never a hex: a fixed tone is legible in one theme and lost in the other.</p>
 */
const STAGE_TAG = {
  Orange: { severity: 'warn' },
  Green: { severity: 'success' },
  Blue: { severity: 'info' },
  Red: { severity: 'danger' },
  Grey: { severity: 'secondary' },
  Teal: { pt: { root: { class: 'bg-category-teal-surface text-category-teal' } } },
  Indigo: { pt: { root: { class: 'bg-category-indigo-surface text-category-indigo' } } },
  Pink: { pt: { root: { class: 'bg-category-pink-surface text-category-pink' } } },
  Fuchsia: { pt: { root: { class: 'bg-category-fuchsia-surface text-category-fuchsia' } } },
  Lime: { pt: { root: { class: 'bg-category-lime-surface text-category-lime' } } },
  Cyan: { pt: { root: { class: 'bg-category-cyan-surface text-category-cyan' } } },
} as const satisfies Record<StageColor, StageTagLook>;

export const STAGE_COLORS = Object.keys(STAGE_TAG) as readonly StageColor[];

/** The look of a stage's tag. A piece with no colour to give (no stage) reads as a new stage does. */
export const stageTag = (color: StageColor | null | undefined): StageTagLook =>
  STAGE_TAG[color ?? 'Orange'];

/**
 * The look of the tag a piece's stage wears: its stage's colour — or, once the stage was deleted, a neutral grey. A
 * piece whose stage went keeps the name and no `stageId`; the colour left with the stage, and `stageTag(null)` would
 * draw it orange, the colour of a stage the tenant just added.
 */
export const pieceStageTag = (
  line: Pick<TrackedOrderLineDto, 'stageId' | 'stageColor'>,
): StageTagLook => (line.stageId == null ? { severity: 'secondary' } : stageTag(line.stageColor));

/**
 * Whether ikas's parcel has left — Kargolandı or Teslim edildi: what makes a cancel's conflict urgent. A cancelled
 * order whose parcel has left has a parcel to stop (red); one ikas still has open only has its cancel there left to make
 * (amber).
 */
export const parcelHasLeft = (channelStatus: TrackedOrderStatus | null | undefined): boolean =>
  channelStatus === 'Shipped' || channelStatus === 'Delivered';

/**
 * Whether ikas's conflict ("Çakışma") is red: only a cancelled order whose parcel has left in ikas (shipped or delivered
 * there) — a parcel to stop. A returned order's parcel is already back, so whatever ikas shows, what is left is only the
 * return to be made there (amber). Reads ikas's word alone: a parcel of DHL's export is the other conflict, coloured by
 * {@link dhlConflictIsUrgent}. The server's rule is `TrackedOrder.InChannelConflict`; this only colours it.
 */
export const conflictIsUrgent = (
  status: TrackedOrderStatus,
  channelStatus: TrackedOrderStatus | null | undefined,
): boolean => status === 'Cancelled' && parcelHasLeft(channelStatus);

/**
 * Whether the DHL conflict ("DHL çakışma", a cancelled order holding DHL's parcel) is red, read by DHL's own step: on the
 * road, at a branch, out with the courier, delivered or on its way back the parcel is still to be stopped (red); one DHL
 * has brought back (`Returned`) is already back, so what is left is only the match to take off (amber). The server's rule
 * is `TrackedOrder.InDhlConflict`; this only colours it.
 */
export const dhlConflictIsUrgent = (carrierStep: CarrierStep | null | undefined): boolean =>
  carrierStep != null && carrierStep !== 'Returned';

/**
 * The carriers the tenant ships with, offered in "Kargo bilgisi" — brand names, the same in every language. The box
 * stays editable: ikas sends whatever carrier the web shop was set up with, and one that is not listed is typed as it is.
 */
export const CARRIERS = ['DHL eCommerce', 'Yurtiçi Kargo', 'PTT Kargo', 'Sürat Kargo'] as const;

/** The carrier "Kargo bilgisi" opens with when the order holds none: the tenant ships by DHL. */
export const DEFAULT_CARRIER = CARRIERS[0];

/** Whether a column is one a product's own variants offer a choice in — not the personalization, not "no column". */
export const isChoiceField = (field: LineField): field is ChoiceField =>
  (CHOICE_FIELDS as readonly LineField[]).includes(field);

/**
 * A product's options the tenant files under one column, in the product's order — one for most pieces, a "1. CHARM" and a
 * "2. CHARM" under Figür for a necklace sold with two charms. The server's own rule (`TrackedOrderLineDrafts.OptionsOf`).
 */
export function optionsOf(
  variants: readonly CatalogVariant[],
  mappings: readonly VariantMappingDto[],
  field: LineField,
): CatalogVariant[] {
  const fieldOf = new Map(mappings.map((m) => [m.variantTypeName, m.field]));
  return variants.filter((v) => fieldOf.get(v.name) === field);
}

/**
 * The values a product is sold in for one column: every option of it the tenant files there — the server's own rule
 * (`TrackedOrderLineDrafts.Offered`), so the form offers exactly what it will accept.
 */
export function offered(
  variants: readonly CatalogVariant[],
  mappings: readonly VariantMappingDto[],
  field: LineField,
): string[] {
  return [...new Set(optionsOf(variants, mappings, field).flatMap((v) => v.values))];
}

/**
 * One of a piece's choices as the form holds it: the column, the web-shop option its list picks under ("1. CHARM") and
 * the pick. No option for a plating from the tenant's own list, or for a value no option of the product holds.
 */
export interface ChoiceSlot {
  field: ChoiceField;
  option: string | null;
  value: string | null;
  /**
   * The plating the piece came with under another option than the list's, shown in the list ({@link choiceSlots}):
   * while the box still holds it, it goes back under its own option.
   */
  original?: { option: string | null; value: string };
}

/**
 * A slot as the server takes it: the plating the piece came with, left in its box, under its own option; anything
 * picked, under the list's.
 */
export function choiceOf({ field, option, value, original }: ChoiceSlot): {
  field: ChoiceField;
  option: string | null;
  value: string | null;
} {
  return {
    field,
    option: original && value === original.value ? original.option : option,
    value,
  };
}

/**
 * A piece's choices laid out as the form draws them: one per option the product files under each column, in the
 * columns' order and then the product's — two for a necklace sold with two charms — and one from the tenant's own list of
 * platings when the web shop sells the product in none. Each holds what the piece holds under that option; one the
 * owner has since filed under another column moves to it, and one filed under no column leaves the form (the server
 * keeps it with the web shop's own options).
 *
 * <p>A piece has one plating: one held under an option with no list here — the web shop's for a product it no longer
 * sells that way, or the tenant's own list's for a product the web shop now sells in platings — shows in the plating list,
 * and a pick there replaces it. Anything else held under an option the product no longer has, or under none, follows at
 * the end as it is held: saved again, the piece keeps what the customer ordered. A blank one there is no choice, and
 * goes.</p>
 */
export function choiceSlots(
  variants: readonly CatalogVariant[],
  mappings: readonly VariantMappingDto[],
  holds: readonly ChoiceSlot[],
): ChoiceSlot[] {
  const fieldOf = new Map(mappings.map((m) => [m.variantTypeName, m.field]));
  const lists = CHOICE_FIELDS.flatMap((field) => {
    const options: (string | null)[] = optionsOf(variants, mappings, field).map((v) => v.name);
    return (field === 'Plating' && !options.length ? [null] : options).map((option) => ({
      field,
      option,
    }));
  });

  const unused = holds.flatMap((slot) => {
    const choice = choiceOf(slot);
    const filed =
      choice.option === null ? choice.field : (fieldOf.get(choice.option) ?? choice.field);
    return isChoiceField(filed) ? [{ slot, choice: { ...choice, field: filed } }] : [];
  });
  const take = (at: number) => unused.splice(at, 1)[0];

  // An option names its list wherever it is filed; a choice with none is its column's.
  const laid: ChoiceSlot[] = lists.map((list) => {
    const at = unused.findIndex(({ choice }) =>
      choice.option === null
        ? list.option === null && list.field === choice.field
        : list.option === choice.option,
    );
    if (at < 0) return { ...list, value: null };
    const { slot, choice } = take(at);
    return reused(slot, { ...list, value: choice.value });
  });

  const box = laid.findIndex((slot) => slot.field === 'Plating' && !slot.value);
  const plating = unused.findIndex(({ choice }) => choice.field === 'Plating' && !!choice.value);
  if (box >= 0 && plating >= 0) {
    const { slot, choice } = take(plating);
    if (choice.value)
      laid[box] = reused(slot, {
        ...laid[box],
        value: choice.value,
        original: { option: choice.option, value: choice.value },
      });
  }

  return [
    ...laid,
    ...unused
      .filter(({ choice }) => !!choice.value)
      .map(({ slot, choice }) => reused(slot, choice)),
  ];
}

/** The held slot itself when it is already laid out as wanted, so the form keeps its box's state. */
function reused(held: ChoiceSlot, wanted: ChoiceSlot): ChoiceSlot {
  return held.field === wanted.field &&
    held.option === wanted.option &&
    held.value === wanted.value &&
    held.original?.option === wanted.original?.option &&
    held.original?.value === wanted.original?.value
    ? held
    : wanted;
}

/** The columns in the order a piece's attributes are read — the drawer, the comparison and the list's row. */
export const READ_ORDER = [
  'Figure',
  'Size',
  'ChainType',
  'Plating',
  'StoneStyle',
  'DesignTemplate',
] as const satisfies readonly ChoiceField[];

/**
 * A piece's attributes — figure, size, chain, plating, stone, design by the tenant's column, then the web shop's own
 * options no column takes by their name — the one list the drawer shows and the comparison compares. A column's one
 * value reads under the column; two are named by their options ("1. CHARM", "2. CHARM"), so the two cannot trade
 * places. A value with no option reads under its column.
 */
export function setAttributes(
  line: TrackedOrderLineDto,
): ({ field: LineField; value: string } | { name: string; value: string })[] {
  return [...READ_ORDER, 'Ignored' as const].flatMap((field) => {
    const held = line.choices.filter((choice) => choice.field === field);
    return held.map(({ option, value }) =>
      option !== null && (held.length > 1 || field === 'Ignored')
        ? { name: option, value }
        : { field, value },
    );
  });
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
