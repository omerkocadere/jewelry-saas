<!-- Shared by every Noktacode repo, byte-identical. Edit it in Noktacode.Core and run tools/sync-shared-rules.ps1. -->

## How to work here

- **Mobile-first.** Build the 375 px layout first and widen it; a flow that needs a wide screen is broken. Verify at
  375×667 (Playwright MCP) before calling a screen done.
- **Write it right, not patched.** Fix root causes; if the old shape is in the way, rewrite it. Improve what you pass
  through, pragmatically.
- **Verify, never assert.** No "this should work". Run every check, test and probe yourself and show the output;
  never hand the owner homework. Fix real review minors in the same run (a skill's "defer minors" rule loses here).
  The closing report's open list holds only product decisions, each a plain yes/no.
- **Judge against best practice, not convention.** A convention that is itself a smell (a type that wraps nothing, a
  god-component, logic in an endpoint or template) gets fixed, not copied. Convention only breaks ties between equally
  correct options.
- **Don't blindly agree**, the owner's own instructions included. Check the source, say the verdict, then act. Never
  delete an existing pattern until you've confirmed it isn't deliberate.
- **No premature abstraction.** Before adding a type, layer or marker, show the simple version is wrong.
- **A rule holds at every layer.** What the form, the validator and the domain call required, the table enforces too
  (`NOT NULL`, or a `CHECK` when it depends on another column); a migration backfills old rows so the rule can be added.
- Latest .NET 10 / C# 14 / Angular 22 idioms only. Business logic stays out of endpoints, components and templates.
  Raise real risks (leaks, races, N+1), not theoretical ones.
- `CLAUDE.md` and `.claude/rules/` hold only what a session would get wrong while build, lint and tests stay green.

## Before writing code

- Before each plan run `npx skills update` (skills are pinned in `skills-lock.json`).
- Angular, in every session and every subagent brief: load the `angular-developer` skill and read the `references/`
  that cover the task, and ask the Angular CLI MCP (`get_best_practices`, `search_documentation`) before writing; a new
  app starts from `angular-new-app`.
- PrimeNG: ask the `#primeng` MCP (`version`, `get_component`) and load the matching `primeng:*` skill before writing
  PrimeNG code or a rule about PrimeNG.
- .NET: ask `#microsoft-docs` (Microsoft Learn MCP) and `#context7` before writing; use the framework's current
  built-in feature over a hand-rolled one.
- Security-sensitive changes (auth, tokens, cookies, input handling, secrets, CI permissions) get a focused
  `security-audit` skill review before the task is done; its real findings are fixed in the same run.

## Git

- Several Claude sessions run at once: never switch the branch of a working tree another session uses, and never leave
  anything staged in the real index. In a shared tree commit through a private index (`GIT_INDEX_FILE` as a Windows
  path inside the git dir; `mktemp` under Git Bash writes to the real index), then reset the real index for your paths.
