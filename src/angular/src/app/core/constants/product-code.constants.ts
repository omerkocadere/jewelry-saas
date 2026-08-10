/**
 * Length bounds on a product code — a hand-kept mirror of `ProductCodeRules` in
 * `Domain/Products/ProductCodeRules.cs`, which is the single source of truth and carries the full
 * reasoning for both numbers. **Change them there first, then here.**
 *
 * A mirror and not a generated constant because Orval emits TypeScript *types*, not values: even a
 * `maxLength` in the OpenAPI schema would not produce something importable. Same arrangement as
 * `Roles.cs` → `app-roles.ts`.
 *
 * Two features depend on them agreeing — the product form authors a code, the transfer dialog looks
 * one up — and the backend validator is authoritative either way, so drifting here buys nothing but
 * a 400 the user could have been spared.
 */

/** Shortest accepted code. Mirrors `ProductCodeRules.MinLength`. */
export const PRODUCT_CODE_MIN_LENGTH = 3;

/** Longest accepted code, and the `Product.Code` column width. Mirrors `ProductCodeRules.MaxLength`. */
export const PRODUCT_CODE_MAX_LENGTH = 9;
