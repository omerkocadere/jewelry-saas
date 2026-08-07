/**
 * Length bounds on a product code, mirroring `ProductCodeRules` on the backend. Two features enter
 * one — the product form authors it, the transfer dialog looks one up — and they must not disagree
 * with each other or with the server.
 *
 * The floor is 3 because that is the shortest a generated code's prefix can be: every seeded
 * `Category.Code` is three letters and no endpoint creates or edits one, so a generated code is
 * always `{3 letters}-{5 digits}`. It can never reject one of those; it rejects a hand-typed one or
 * two characters, which is a keystroke rather than a code.
 */
export const PRODUCT_CODE_MIN_LENGTH = 3;

/** The `Product.Code` column width (`ProductConfiguration`). */
export const PRODUCT_CODE_MAX_LENGTH = 20;
