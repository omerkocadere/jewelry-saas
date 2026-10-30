import type { TrackedOrderLineChoiceRequest, UpdateTrackedOrderCommand } from '@core/api/models';

/** What the "Güncelle" form saves of an order — the command without what only says how to save it. */
export type OrderSave = Omit<UpdateTrackedOrderCommand, 'id' | 'markUpdated' | 'customerChange'>;

/**
 * The tenant's terms: what it decides about any order, and whether the money came — none of which the web shop writes, so
 * changing them marks no web order (the server's `TrackedOrder.TermsParts`).
 */
const TERMS = new Set<keyof OrderSave>([
  'specialShipDate',
  'isUrgent',
  'note',
  'paymentNote',
  'paymentStatus',
]);

/**
 * A piece's choices as one comparable set: the ones made, by column, option and value. The form lays them out in its
 * lists' order, a blank list among them; the order read holds them in ikas's, with none blank.
 */
const madeChoices = (choices: readonly TrackedOrderLineChoiceRequest[] | null) =>
  (choices ?? [])
    .flatMap(({ field, option, value }) => (value ? [{ field, option, value }] : []))
    .sort(
      (a, b) =>
        a.field.localeCompare(b.field) ||
        (a.option ?? '').localeCompare(b.option ?? '') ||
        a.value.localeCompare(b.value),
    );

/**
 * Everything a save holds but the terms, as one comparable value. A piece's "Görsele göre punta" is the tenant's too: the
 * sync keeps it, and the server leaves it out of the pieces it compares.
 */
const ikasOwned = (save: OrderSave): string =>
  JSON.stringify(
    Object.entries({
      ...save,
      lines: save.lines.map((piece) => ({
        ...piece,
        fontByImage: false,
        choices: madeChoices(piece.choices),
      })),
    })
      .filter(([key]) => !TERMS.has(key as keyof OrderSave))
      .sort(([a], [b]) => a.localeCompare(b)),
  );

/**
 * Whether a save changes what the web shop owns — the customer, the address, the payment method, the amount, the gift
 * note, the pieces, the day it was placed. The same line the server draws (`TrackedOrder.Edit`): such a change marks a web order
 * "Güncellendi" on its own, or the next sync would take it back.
 */
export function changesWhatIkasOwns(before: OrderSave, after: OrderSave): boolean {
  return ikasOwned(before) !== ikasOwned(after);
}

/**
 * The order's "Güncellendi" switch. A web order whose save changes what the web shop owns is marked whatever the switch
 * says, so it shows on and closed; otherwise it shows what the tenant holds — a web order changed in nothing may be handed
 * back to ikas by turning it off.
 */
export function markSwitchState(
  isWeb: boolean,
  dirty: boolean,
  held: boolean,
): { on: boolean; locked: boolean } {
  return isWeb && dirty ? { on: true, locked: true } : { on: held, locked: false };
}

/** What a piece keeps of itself when the tenant gives it another product. */
interface HeldPiece {
  id: number | null;
  quantity: number | null;
  unitPrice: number | null;
  personalization: string;
  fontByImage: boolean;
}

/**
 * "Ürünü değiştir": another product, the same piece — what to write and how many stay; the choices are the new
 * product's. A web order's piece keeps its price too: the web shop's, with no box on the form to set it.
 */
export function productChanged<T extends HeldPiece>(held: T, fresh: T, isWeb: boolean): T {
  return {
    ...fresh,
    id: held.id,
    quantity: held.quantity,
    personalization: held.personalization,
    fontByImage: held.fontByImage,
    ...(isWeb ? { unitPrice: held.unitPrice } : {}),
  };
}

/** Whether the save is about to mark a web order that was not marked: said under the save button before it is pressed. */
export function marksOnSave(isWeb: boolean, dirty: boolean, markedBefore: boolean): boolean {
  return isWeb && dirty && !markedBefore;
}

/**
 * Whether the save takes a web order's mark off — the switch turned off on an order that held it. The order then follows
 * ikas again, and ikas's next change of it rewrites what the tenant set right: the form asks before it sends.
 */
export function unmarksOnSave(isWeb: boolean, markedBefore: boolean, switchOn: boolean): boolean {
  return isWeb && markedBefore && !switchOn;
}
