/**
 * The largest money amount any product command accepts, mirroring the single
 * `LessThanOrEqualTo(9_999_999.99m)` that `ProductCommandValidatorBase` applies to fixed cost, sold
 * price and the sold-price filter bounds alike.
 *
 * One name because it is one server rule: it was spelled out five times across three screens, in two
 * different notations, so raising the server bound would have moved some fields and not others —
 * and the ones left behind reject a value the server would have taken.
 */
export const MAX_MONEY_AMOUNT = 9_999_999.99;
