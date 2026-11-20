import type { CatalogVariant, TrackedOrderLineDto, VariantMappingDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  choiceOf,
  choiceSlots,
  conflictIsUrgent,
  dhlConflictIsUrgent,
  kindSeverity,
  parcelHasLeft,
  pieceStageTag,
  setAttributes,
  stageTag,
  type ChoiceSlot,
} from './order-labels';

// A resend after a return is the sale taken again: grey. A repair is work still owed: orange.
describe('kindSeverity', () => {
  it('is grey for a resend after a return and orange for a repair', () => {
    expect(kindSeverity('ResendAfterReturn')).toBe('secondary');
    expect(kindSeverity('Repair')).toBe('warn');
  });
});

// A stage that was deleted is no stage's colour any more: its name stays on the piece, drawn in the neutral grey.
describe('pieceStageTag', () => {
  it('draws a deleted stage grey, whatever colour it had', () => {
    // Fails if: pieceStageTag falls back to stageTag(null), which is orange.
    expect(pieceStageTag({ stageId: null, stageColor: null })).toEqual({ severity: 'secondary' });
    // Fails if: the colour of a stage the piece no longer stands on is still read.
    expect(pieceStageTag({ stageId: null, stageColor: 'Teal' })).toEqual({ severity: 'secondary' });
  });

  it('draws a stage in the colour the tenant gave it', () => {
    // Fails if: the colour is dropped for a piece that stands on a stage.
    expect(pieceStageTag({ stageId: 4, stageColor: 'Teal' })).toEqual(stageTag('Teal'));
  });
});

// What makes a conflict urgent: ikas's parcel has left. Open there is only the cancel to make; an unread status is no parcel.
describe('parcelHasLeft', () => {
  it('is true for a parcel on its way or delivered, and for nothing else', () => {
    expect(parcelHasLeft('Shipped')).toBe(true);
    expect(parcelHasLeft('Delivered')).toBe(true);
    for (const status of ['Open', 'Returned', 'Cancelled', null, undefined] as const)
      expect(parcelHasLeft(status), `${status}`).toBe(false);
  });
});

// Red is a parcel to stop: a cancelled order whose parcel has left in ikas. A returned order's parcel is already back,
// whatever ikas shows, so what is left there is only the return to be made — amber.
describe('conflictIsUrgent', () => {
  it('is red for a cancelled order whose parcel has left, and for nothing else', () => {
    expect(conflictIsUrgent('Cancelled', 'Shipped')).toBe(true);
    expect(conflictIsUrgent('Cancelled', 'Delivered')).toBe(true);
    expect(conflictIsUrgent('Cancelled', 'Open')).toBe(false);
    expect(conflictIsUrgent('Cancelled', null)).toBe(false);
    for (const ikas of ['Open', 'Shipped', 'Delivered', null] as const)
      expect(conflictIsUrgent('Returned', ikas), `Returned / ${ikas}`).toBe(false);
  });

  // ikas's conflict reads ikas's word alone: a DHL parcel is the other conflict, coloured by its own rule below.
  it('reads ikas’s status alone, whatever DHL holds of the order', () => {
    expect(conflictIsUrgent('Cancelled', 'Open')).toBe(false);
    expect(conflictIsUrgent('Cancelled', null)).toBe(false);
    expect(conflictIsUrgent('Cancelled', 'Shipped')).toBe(true);
  });
});

// The DHL conflict is a cancelled order holding DHL's parcel. Red while the parcel is still out — on the road, with the
// courier, undelivered, delivered or coming back: a parcel to stop — and amber once DHL has brought it back, when only the
// match is left to take off.
describe('dhlConflictIsUrgent', () => {
  it('is red while DHL’s parcel is still out', () => {
    for (const step of ['InTransit', 'Undelivered', 'Delivered', 'ComingBack'] as const)
      expect(dhlConflictIsUrgent(step), step).toBe(true);
  });

  it('is amber once DHL has brought the parcel back, and for an order holding none', () => {
    expect(dhlConflictIsUrgent('Returned')).toBe(false);
    expect(dhlConflictIsUrgent(null)).toBe(false);
    expect(dhlConflictIsUrgent(undefined)).toBe(false);
  });
});

const piece = (choices: TrackedOrderLineDto['choices']): TrackedOrderLineDto =>
  ({ choices }) as unknown as TrackedOrderLineDto;

/** The necklace sold with a first and a second charm, as the web shop lists its options. */
const necklace: CatalogVariant[] = [
  { name: '1. CHARM', values: ['NAZAR', 'GÖZ'] },
  { name: '2. CHARM', values: ['KALP', 'AY'] },
  { name: 'Zincir Çeşidi', values: ['Forse', 'Singapur'] },
  { name: 'Hediye Paketi', values: ['Kutulu'] },
];

const mappings = [
  { variantTypeName: '1. CHARM', field: 'Figure' },
  { variantTypeName: '2. CHARM', field: 'Figure' },
  { variantTypeName: 'Zincir Çeşidi', field: 'ChainType' },
  { variantTypeName: 'Hediye Paketi', field: 'Ignored' },
  { variantTypeName: 'Kaplama', field: 'Plating' },
] as VariantMappingDto[];

describe('choiceSlots', () => {
  // One list an option, in the columns' order: the two charms, the chain, and the tenant's own platings, since the web
  // shop sells the necklace in none. An option no column takes draws no list.
  it('lays one slot per option a column takes, and a plating from the tenant’s list when the product has none', () =>
    expect(choiceSlots(necklace, mappings, [])).toEqual([
      { field: 'Figure', option: '1. CHARM', value: null },
      { field: 'Figure', option: '2. CHARM', value: null },
      { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
      { field: 'Plating', option: null, value: null },
    ]));

  it('holds each value under its own column and option, whatever order the piece holds them in', () =>
    expect(
      choiceSlots(necklace, mappings, [
        { field: 'Plating', option: null, value: 'GOLD' },
        { field: 'Figure', option: '2. CHARM', value: 'KALP' },
        { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
      ]),
    ).toEqual([
      { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
      { field: 'Figure', option: '2. CHARM', value: 'KALP' },
      { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
      { field: 'Plating', option: null, value: 'GOLD' },
    ]));

  // Saved again, the piece keeps what the customer ordered: a value under an option the web shop has since dropped, and
  // a part no option holds. A blank list of the old layout is no choice, and goes.
  it('keeps a held value that no slot takes at the end, as it is held, and drops a blank one', () => {
    const held: ChoiceSlot[] = [
      { field: 'Figure', option: '3. CHARM', value: 'YILDIZ' },
      { field: 'Figure', option: '1. CHARM', value: 'GÖZ' },
      { field: 'Figure', option: null, value: 'TAÇ' },
      { field: 'Size', option: 'Zincir Uzunluğu', value: null },
    ];

    expect(choiceSlots(necklace, mappings, held)).toEqual([
      { field: 'Figure', option: '1. CHARM', value: 'GÖZ' },
      { field: 'Figure', option: '2. CHARM', value: null },
      { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
      { field: 'Plating', option: null, value: null },
      { field: 'Figure', option: '3. CHARM', value: 'YILDIZ' },
      { field: 'Figure', option: null, value: 'TAÇ' },
    ]);
  });

  // A piece has one plating, shown in the one plating box however it came: picked from the tenant's list before the web
  // shop sold the product in platings, or under a web-shop option the product no longer has (or never had, on a piece
  // the catalogue never knew). The box remembers where it came from.
  it('shows a plating with no list of its own in the plating list, remembering its option', () => {
    expect(
      choiceSlots([{ name: 'Kaplama', values: ['Gold', 'Rose'] }], mappings, [
        { field: 'Plating', option: null, value: 'GOLD' },
      ]),
    ).toEqual([
      {
        field: 'Plating',
        option: 'Kaplama',
        value: 'GOLD',
        original: { option: null, value: 'GOLD' },
      },
    ]);
    expect(
      choiceSlots([], mappings, [{ field: 'Plating', option: 'Kaplama', value: 'Gold' }]),
    ).toEqual([
      {
        field: 'Plating',
        option: null,
        value: 'Gold',
        original: { option: 'Kaplama', value: 'Gold' },
      },
    ]);
    expect(
      choiceSlots(necklace, mappings, [
        { field: 'Plating', option: 'Eski Kaplama', value: 'Gold' },
      ]).at(-1),
    ).toEqual({
      field: 'Plating',
      option: null,
      value: 'Gold',
      original: { option: 'Eski Kaplama', value: 'Gold' },
    });
  });

  // Laid out again, a plating the box still holds is the same box, and a picked one stays picked.
  it('lays a plating shown in another option’s list out the same way again', () => {
    const once = choiceSlots([], mappings, [
      { field: 'Plating', option: 'Kaplama', value: 'Gold' },
    ]);
    const picked: ChoiceSlot[] = [{ ...once[0], value: '22 K' }];

    expect(choiceSlots([], mappings, once)).toEqual(once);
    expect(choiceSlots([], mappings, picked)).toEqual([
      { field: 'Plating', option: null, value: '22 K' },
    ]);
  });

  // The owner files the chain's option under Boy / ölçü while the form is open, and the gift box under no column: the
  // server has moved the stored choices with the filing, so the form follows it.
  it('moves a held choice to the column its option is filed under now, and lets one filed under none go', () =>
    expect(
      choiceSlots(
        necklace,
        [
          ...mappings.filter((m) => m.variantTypeName !== 'Zincir Çeşidi'),
          { variantTypeName: 'Zincir Çeşidi', field: 'Size' },
          { variantTypeName: 'Eski Figür', field: 'Ignored' },
        ] as VariantMappingDto[],
        [
          { field: 'ChainType', option: 'Zincir Çeşidi', value: 'Forse' },
          { field: 'Figure', option: 'Eski Figür', value: 'AY' },
        ],
      ),
    ).toEqual([
      { field: 'Figure', option: '1. CHARM', value: null },
      { field: 'Figure', option: '2. CHARM', value: null },
      { field: 'Size', option: 'Zincir Çeşidi', value: 'Forse' },
      { field: 'Plating', option: null, value: null },
    ]));
});

describe('choiceOf', () => {
  // Left in its box, the plating goes back under the option the piece holds it under, so the server keeps it as it is;
  // a pick is the box's list's.
  it('sends a plating left as it came under its own option, a pick under the list’s', () => {
    const slot: ChoiceSlot = {
      field: 'Plating',
      option: null,
      value: 'Gold',
      original: { option: 'Kaplama', value: 'Gold' },
    };

    expect(choiceOf(slot)).toEqual({ field: 'Plating', option: 'Kaplama', value: 'Gold' });
    expect(choiceOf({ ...slot, value: '22 K' })).toEqual({
      field: 'Plating',
      option: null,
      value: '22 K',
    });
  });
});

describe('setAttributes', () => {
  // One value in a column reads under the column ("Figür"); two are named by their options, so a first and a second
  // charm cannot trade places. The web shop's options no column takes come last, by their name.
  it('names a column’s one value by the column, two by their options, and the unfiled options last', () => {
    expect(
      setAttributes(piece([{ field: 'Figure', option: 'Figür Çeşitleri', value: 'Kalp' }])),
    ).toEqual([{ field: 'Figure', value: 'Kalp' }]);
    expect(
      setAttributes(
        piece([
          { field: 'Ignored', option: 'Hediye Paketi', value: 'Kutulu' },
          { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
          { field: 'ChainType', option: 'Zincir Çeşidi', value: 'Forse' },
          { field: 'Size', option: 'Zincir Uzunluğu', value: '50 cm' },
          { field: 'Figure', option: '2. CHARM', value: 'KALP' },
        ]),
      ),
    ).toEqual([
      { name: '1. CHARM', value: 'NAZAR' },
      { name: '2. CHARM', value: 'KALP' },
      { field: 'Size', value: '50 cm' },
      { field: 'ChainType', value: 'Forse' },
      { name: 'Hediye Paketi', value: 'Kutulu' },
    ]);
  });

  // A part no option holds (a joined text split past its last option) has no name of its own: it reads under the column.
  it('reads a value with no option under its column', () =>
    expect(
      setAttributes(
        piece([
          { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
          { field: 'Figure', option: null, value: 'TAÇ' },
        ]),
      ),
    ).toEqual([
      { name: '1. CHARM', value: 'NAZAR' },
      { field: 'Figure', value: 'TAÇ' },
    ]));
});
