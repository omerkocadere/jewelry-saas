# Patches

Applied automatically by `patch-package` via the `postinstall` script. Each one is a workaround
for an upstream bug, not a customisation — delete it as soon as upstream ships a fix.

## `primeng+22.0.0.patch`

**Symptom:** opening any `<p-menu popup>` throws `ReferenceError: parentId_r3 is not defined`
and the menu never renders. Hits all three call sites — the profile menu, the AI Studio
download menu, and the AI Studio variation menu.

**Cause:** PrimeNG's `Menu` template tracks its items with an expression that reads `parentId`,
a context variable belonging to the *enclosing* `<ng-template #recursiveItems>`:

```html
@for (item of items; track menuitemId(item, parentId, i); let i = $index) {
```

Angular hoists `@for` track expressions into a **static** function, so only the item, `$index`
and component properties are legally in scope — an outer template's context variable is not.
Angular 22.0.0 tolerated it by emitting `this.parentId`, which is simply `undefined` on `Menu`,
making the key `"undefined_0"`, `"undefined_1"`, … — unique per index, so it worked by accident.
Angular 22.1.0 changed codegen to emit the template-local `parentId_r3` instead, which is not
declared in that scope, so the function throws on the first item.

**Fix:** `track $index`. Because the pre-22.1 key was already effectively index-based, this
reproduces the exact reconciliation behaviour that worked before — it is not a downgrade.

**Remove when:** either PrimeNG stops referencing an outer context variable in the track
expression, or Angular restores the old resolution. Bumping either package makes
`patch-package` fail loudly if the patched lines have moved, so this cannot rot silently.
