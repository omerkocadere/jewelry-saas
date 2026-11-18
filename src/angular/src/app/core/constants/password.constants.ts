/**
 * The two bounds of every password the app sets, mirroring the server's `PasswordRules`: at least
 * the floor Identity enforces, and at most the longest the login accepts — a longer one could never
 * sign in. `newPassword()` reads both; the profile's current-password box reads the ceiling.
 *
 * `PasswordRulesTests` on the server reads these two numbers from this file and fails when they
 * drift. Change `PasswordRules` first.
 */
export const PASSWORD_MIN_LENGTH = 6;
export const PASSWORD_MAX_LENGTH = 256;
