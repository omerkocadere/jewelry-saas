---
name: modernize
description: Brings Angular files up to current Angular and PrimeNG standards, checks the screen is mobile-first and responsive, then simplifies. Use whenever the user names a file, component or folder and asks to modernize, clean up, or review it; asks "is this up to date / best practice / still valid in v22"; asks whether a screen works on mobile; or mentions signal forms, signal inputs, responsive layout, or deprecated PrimeNG usage.
---

# Modernize

Given a `.ts`, include its `.html` and `.spec.ts` siblings — most PrimeNG issues live in the template.
Given nothing, use the files changed on this branch. Ignore anything outside `src/angular/`.

**Finish the named file before opening any other.** Neighbours reliably offer louder findings and
attention drifts to them, leaving the file the user actually asked about with the shallowest review of
the run. Then widen: if something the target touches has the same problems, run all three steps on it
too rather than fixing the target around it. Keep it to files you actually had to open, and list them.

## 1. Angular

Run the official migrations first — they also rewrite call sites across the app, which a hand edit
misses:

```powershell
cd src/angular; npx ng generate @angular/core: --help
npx ng generate @angular/core:<name> --path=<target> --insert-todos --dry-run
```

Keep `--path` on the target. Leave `--analysis-dir` at its default — narrowing it is what leaves a
migrated input with a broken call site. `--insert-todos` marks what the schematic refused to migrate;
that's your manual list.

Then `mcp__angular-cli__get_best_practices` for what schematics don't cover.

**Zero schematic hits does not mean the file is fine** — it means the mechanical layer is clean, which
is the least interesting one. Go declaration by declaration and account for every provider, import,
field, method and binding; the ones you can't justify are the findings. Three questions each:

1. **Is it still used at all?** Dead providers and module imports survive refactors invisibly —
   nothing errors, and grepping the symbol finds only its own declaration. Check consumers.
2. **Is the framework doing the work, or is the code doing it by hand?**
3. **Is the same job done two different ways nearby?** The correct pattern is usually already in the
   file or folder; the finding is the code that didn't follow it.

Report everything in one go, including what you judged fine and why. A file the user has to
interrogate three times to empty was never actually reviewed.

**Forms move to Signal Forms.** Stable in v22 and what `get_best_practices` names as the default;
`FormBuilder` is the old shape here, not an equal alternative. No schematic exists, so read both the
API (`references/signal-forms.md` in the `angular-developer` skill) and the per-control binding
(`get_example(<component>, 'signal-forms')` — PrimeNG publishes one for every form component and it's
the only place the correct binding is written; don't infer it from the reactive-forms example).
Convert the whole form or none of it, and check validators have equivalents before starting.

## 2. PrimeNG

`mcp__plugin_primeng_primeng__validate_usage` on each template, then `get_component` for anything it
flags and `get_guide` (`migration`) for replacements. Two traps: `validate_usage` checks props, not
whether the component itself is deprecated; and `class` vs `styleClass` are not interchangeable on
overlays — `class` hits the host, `styleClass` the panel.

## 3. Responsive

Read the template at phone width first. Tailwind is mobile-first: the unprefixed utility **is** the
phone, and `sm:` / `md:` / `lg:` only add to it. A `max-*:` variant is the tell that the base was
written for desktop and is being undone downward — invert it instead of stacking another override.

What actually breaks:

- **Fixed widths** on anything that must fit 360px. Pair them with `max-w-full`, and put `min-w-0` on
  any flex child holding text — without it the content refuses to shrink and the page scrolls
  sideways.
- **Wide content** — tables, chart canvases, long code — scrolls inside its own `overflow-x-auto`
  container. The page body never scrolls horizontally.
- **Multi-column layouts** start at one column: `grid-cols-1 sm:grid-cols-2 lg:grid-cols-4`.
- **Hover-only meaning.** A row action that only appears on hover, a tooltip that carries the whole
  explanation — touch has no hover. Needs a tap path, or `tooltipEvent="both"`.
- **`size="small"`** belongs on dense desktop screens; on the phone branch it puts controls under the
  44px touch minimum.

`NavigationStore.isMobile()` is the app's own line at <1024px (Tailwind `lg`), for what a class can't
express — a different component, not a different width. Prefer the class.

## 4. Simplify

Invoke the `simplify` skill on what changed.

## Verify

```powershell
cd src/angular; npm run build && npm run lint
```

That's the whole bar. Neither catches a lost `pTemplate` or `styleClass`, and neither has a viewport
at all, so when rendering or layout changed, name the screen **and the width** that still needs a
human look instead of trying to prove it yourself.

Honour `.claude/rules/frontend.md` and `docs/DESIGN-SYSTEM.md` throughout. Report what changed, what
you deliberately left alone, and anything behavioural you didn't apply unilaterally.
