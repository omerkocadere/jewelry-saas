# KuyumSmart

**Multi-tenant B2B SaaS** for jewelry stores: upload product images, generate AI visuals, create
marketing content, publish to social. Many stores share one instance under **strict tenant isolation**.

**Stack:** .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 22 (standalone, zoneless,
PrimeNG 22, Tailwind v4) + Orval.
**Structure:** `src/backend/{Domain,Application,Infrastructure,Api}` (dependencies flow inward,
Infrastructure implements Application interfaces) · `src/angular` · `docs/` · `tools/`

**Where the rest lives.** `.claude/rules/backend.md` and `.claude/rules/frontend.md` load
automatically when you open a matching file — read the relevant one before writing code there.
Deep dives live in `docs/` (topic subfolders, `ls -R` it; filenames say what they cover) — read
`docs/ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md` before any AI Studio work.
After adding a feature, run the `update-reference` skill to keep `docs/` in sync.

---

## How to work here

> [!IMPORTANT]
> **North-star — the world's #1 jewelry AI image tool.** Judge every AI Studio decision on the
> **quality of the generated image**, not on whether the pipeline runs. Quality beats convenience.

> [!IMPORTANT]
> **Write it right, not patched.** Fix root causes; never stack a workaround onto existing code.
> If the old shape is in the way, rewrite it — a method, a component, or the whole file.

> [!IMPORTANT]
> **Mobile-first, always.** The jeweler works from a phone at the counter, customer waiting. Build
> the 375 px layout first and widen it — never build for a desk and shrink. A flow that needs a wide
> screen is a broken flow. Verify at 375×667 before calling a screen done.
> Details in `.claude/rules/frontend.md` → **Mobile-first**.

**YOU MUST verify, never assert.** Never say "this should work" or "you may need to adjust" — run
the checks below and show the output.

**Check the live source before writing code.** Your training data is stale even for familiar tech:

| Area           | Source                                                                       |
| -------------- | ---------------------------------------------------------------------------- |
| .NET / EF / C# | `#context7` · `#microsoft-docs`                                              |
| Angular        | `angular-developer` skill (carries `#angular-cli` and `ng`)                  |
| PrimeNG        | `#primeng` MCP · `primeng:*` skills — majors break, so check `version` first |

**Convention is never a justification for a smell.** When asked whether something is the right
approach, judge it against real best practice for that stack first, give the honest verdict, then
act on it — move, rename, split, or delete files as needed and verify with a build/lint. If an
existing convention is itself wrong (records/enums under `Interfaces/`, a leaky abstraction, a
god-file or god-component, a type that wraps nothing, business logic in an endpoint or a template),
fix the convention rather than perpetuate it. Cite an existing convention **only** as a tiebreaker
between two equally-correct options — never to defend a smell.

**Don't blindly agree** — some proposals are wrong, **including the user's own instruction to add,
change, or undo something.** Verify against the authoritative source before applying it, and **never
delete an existing pattern assuming it's wrong until you've confirmed it isn't deliberate.** Lead
with what the source says, then act. On major decisions, weigh pros/cons and offer alternatives.

---

## Conventions

- Reach for the **latest** .NET 10 / C# 14 / Angular 22 features — no deprecated constructs or
  legacy patterns, even where the older form still compiles.
- Business logic stays out of endpoints, components, and templates. Composition over inheritance;
  avoid premature abstraction.
- Apply SOLID, KISS, DRY **pragmatically** — when a principle fights simplicity, say so and explain
  the trade-off rather than silently over-engineering.
- **Improve what you encounter**, even pre-existing code you only passed through — pragmatic, not
  dogmatic.
- Raise realistic, high-impact concerns (tenant leaks, race conditions, N+1) — not theoretical ones.

## Never do

- **Never trust a client-supplied tenant ID.** Always read `ICurrentUser.TenantId` from auth claims.
  It is **null for SuperAdmin**. `ITenantScoped` refuses every caller without one — the SuperAdmin
  too — so `TenantId!.Value` is safe behind `ITenantScoped` and nowhere else; a request that also
  declares `IOpenToSuperAdmin` lets a shopless SuperAdmin through, so there (and in anything not
  tenant-scoped) null-check first. Backend FluentValidation is authoritative; never trust frontend
  validation alone.
- **Never hand-edit anything under `src/angular/src/app/core/api/`** — Orval generates it, and it now
  runs with `clean: true`, so anything you add there is wiped on the next run. Regenerate it yourself
  after any backend contract change; never ask the user to.

---

## New feature checklist

Ordered — don't skip or reorder. Layer detail lives in the area rules.

1. `Domain/{Entity}/` — entity (correct base class), enums, `{Entity}Errors.cs`
2. `Infrastructure/Data/Configurations/{Entity}Configuration.cs` — `IEntityTypeConfiguration<T>`
3. `IApplicationDbContext.cs` — add the `DbSet<{Entity}>`
4. Add the migration (command below)
5. `Application/{Entity}/{Operation}/` — Command/Query + Handler (same file), Validator (separate file)
6. `Application/Common/CacheTags.cs` — add the tag constant if the query is cacheable
7. `Api/Endpoints/{Entity}.cs` — endpoint group with the correct auth policy
8. **Localization — all 6 files, none optional:** `Api/Resources/Localization/AppTranslations.{tr,en,de}.json`
   - `angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`
9. Regenerate the API client (below)
10. `src/angular/src/app/features/{feature}/` — component + template + lazy route
11. Run the `update-reference` skill

---

## Commands

```powershell
.\StartKuyumSmart.ps1             # asks: this machine / phone (tunnel) / PROD here / PROD migrations
cd src/backend/Api && dotnet run  # backend only → http://localhost:5122
cd src/angular && npm start       # frontend only → http://localhost:4201
```

**Verify before claiming done** — the bar is compiles clean + lints clean + backend tests green:

```powershell
dotnet build src/backend/Api      # zero errors (builds the whole graph via project refs)
dotnet test src/backend/Tests     # unit tests green
cd src/angular; npm run lint      # no new warnings
cd src/angular; npm run build     # prod build must succeed
```

**Regenerate the API client** — needs **two** terminals; running the generator in the same
terminal as `dotnet run` kills the backend:

```powershell
# Terminal 1 — background; wait for "Now listening on: http://localhost:5122"
cd src/backend/Api && dotnet run
# Terminal 2 — only after the backend is listening
cd src/angular && npm run api
```

**Migrations** — from the repo root:

```bash
dotnet ef migrations add {Name} --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
dotnet ef migrations remove --project src/backend/Infrastructure --startup-project src/backend/Api
dotnet ef database update  --project src/backend/Infrastructure --startup-project src/backend/Api
```

That `database update` is the test database's. **PROD gets its migrations only through `StartKuyumSmart.ps1`,
choice 4**: it lists what PROD lacks, says what each migration does, flags any step that can lose data, and applies
on "PROD". With a release: `app_offline.htm` in, choice 4, the new files, `app_offline.htm` out.

**Config & API keys** → `src/backend/Api/.env` (git-ignored, loaded by DotNetEnv at startup). Nested
keys use `__`, e.g. `ConnectionStrings__ProdConnection`.

**A local run writes to the test database.** `DatabaseServiceExtensions` reads `ProdConnection` only
when the environment is Production; every local run (`dotnet run`, `StartKuyumSmart.ps1` but its PROD choices) uses
`TestConnection` → **`KuyumSmartTest`**. So a browser test creates, records and cancels real data
there — never stub a flow in the browser or stop to ask which database it is. The dev server (4201)
reaches that backend through the tunnel at `https://api.kuyumsmart.com`, so a session cookie handed
to a test browser goes on that domain, not `localhost`.

**Browser-test login** → read the credentials from the env (`.claude/settings.local.json`,
git-ignored) when a test needs a session — don't ask, never commit the values. **One tenant, one
password, three roles**, so anything role-dependent is testable without asking:

| Env key | Role | Reaches |
| --- | --- | --- |
| `KUYUMSMART_TENANTADMIN_EMAIL` | `TenantAdmin` | everything in the tenant, incl. cost and profit |
| `KUYUMSMART_STOCKOFFICER_EMAIL` | `StockOfficer` | store-scoped stock and transfers; product cost yes (they type it), no profit |
| `KUYUMSMART_STORESTAFF_EMAIL` | `StoreStaff` | the counter only; no cost, no profit, its store's kasa and its own vaults |
| `KUYUMSMART_SUPERADMIN_EMAIL` / `_PASSWORD` | `SuperAdmin` | `/platform` screens and impersonation |

The three tenant accounts share `KUYUMSMART_SHARED_PASSWORD`; SuperAdmin keeps its own.

> **Anything withheld by role is verified against the API, never the screen.** Hiding a column in a
> template is an honest UI and never a boundary — the payload is one fetch away in any browser. Log in
> as `StoreStaff` and read the endpoint. A redaction is only real if what it hides cannot be
> reconstructed from what it leaves: `workmanship` plus a purity and a weight *is* the cost.

Tenant-isolation tests still need a second *tenant* account — a SuperAdmin does not stand in for one.

**Prod** → `app.kuyumsmart.com.tr`, self-hosted Windows server behind **IIS** (in-process, so
ASP.NET Core serves `wwwroot`), **Cloudflare DNS-only** — nothing proxies in front. The Azure Web
App the CI deploys to is a test site, not prod.

**Target:** .NET 10 / C# 14 / Angular 22 · **Updated:** August 2026
