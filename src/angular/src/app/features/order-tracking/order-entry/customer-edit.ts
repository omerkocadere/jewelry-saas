/** The edited order's customer as saved, and how many other WhatsApp orders of theirs would move with them. */
export interface SavedCustomer {
  key: string;
  name: string;
  phone: string;
  others: number;
}

/** A name and phone, as typed. */
export interface TypedCustomer {
  name: string;
  phone: string;
}

/**
 * What another name or phone does to the customer's other orders: set right on all of them when the server says it is
 * the same customer spelt otherwise ("Ahmet ornek", "Ahmet Örnek"), or the tenant's to say when it is another one.
 */
export type CustomerEdit = { kind: 'spelling' | 'ask'; others: number } | null;

/**
 * The customer edit an order's form is making. `answer` is the server's key for a name and phone — used only when it is
 * the key of what is typed now, so a reply about the name typed before this one decides nothing.
 */
export const customerEditOf = (
  saved: SavedCustomer | null,
  typed: TypedCustomer | undefined,
  answer: (TypedCustomer & { customerKey: string }) | undefined,
): CustomerEdit => {
  if (!saved || saved.key === '' || saved.others === 0 || !typed) return null;
  if (typed.name === saved.name && typed.phone === saved.phone) return null;
  if (!answer || answer.name !== typed.name || answer.phone !== typed.phone) return null;
  return { kind: answer.customerKey === saved.key ? 'spelling' : 'ask', others: saved.others };
};
