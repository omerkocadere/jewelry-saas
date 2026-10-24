/** A customer already recorded, as the clash warning names them. */
export interface ClashingCustomer {
  id: number;
  name: string;
  allOrders: number;
}

/** A name and phone, as typed. */
export interface TypedNameAndPhone {
  name: string;
  phone: string;
}

/**
 * Another record holding the phone and name typed — the one the dialog offers to merge into, or, on a new customer,
 * the one it opens instead of adding a second. `answer` decides only when it is about what is typed now, so a reply
 * about the name typed before decides nothing; the record being edited is never its own clash.
 */
export const customerClash = (
  selfId: number | null,
  typed: TypedNameAndPhone | undefined,
  answer: (TypedNameAndPhone & { customer: ClashingCustomer | null }) | undefined,
): ClashingCustomer | null => {
  if (!typed || !answer || answer.name !== typed.name || answer.phone !== typed.phone) return null;
  return answer.customer && answer.customer.id !== selfId ? answer.customer : null;
};
