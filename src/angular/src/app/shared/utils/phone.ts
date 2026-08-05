/**
 * Strips mask formatting from a phone field before it reaches the API.
 *
 * The backend stores and returns bare digits — the UI adds the `(555) 123-4567` shape purely for
 * display (see the `mask` pipe on the user and tenant lists). We bind the directive form,
 * `[pInputMask]`, whose inputs are only the mask and its parsing options: there is no `unmask`
 * among them, so the control receives the *formatted* string and the digits have to be recovered at
 * the boundary. (The `p-inputmask` component does still carry `unmask`, so switching to it is the
 * alternative — at the cost of a component where every other field here is a native input.)
 *
 * "No phone" is `null` for every caller — the three commands that take one all declare
 * `phoneNumber: string | null` and their validators skip an empty value. A call site that maps this
 * back to `''` makes "is this phone set?" two different questions depending on which dialog saved.
 */
export function phoneDigits(value: string | null | undefined): string | null {
  return value?.replace(/\D/g, '') || null;
}
