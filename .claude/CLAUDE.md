# KuyumSmart

**Multi-tenant B2B SaaS** for jewelers — the counter (stock, sales, kasa, cari), AI product
visuals, marketing content, online orders. Many tenants share one instance under **strict tenant isolation**.

**Vocabulary.** **Tenant** = the jeweler's business, the SaaS customer (`TenantId`). **Store** = one of its
branches, a şube (`StoreId`). Code never calls the tenant "shop"; only ikas's web shop keeps that word
(`IkasShop*`). `TenantVocabularyTests` and an ESLint rule refuse any other name that says it; the ESLint
rule reads TypeScript only, so a template (`@let`, a template variable) is held by review.

**Stack:** .NET 10 / C# 14 (Minimal API, EF Core, MediatR, Mapster) + Angular 22 (standalone, zoneless,
PrimeNG 22, Tailwind v4, Signal Forms) + Orval.
**Structure:** `src/backend/{Domain,Application,Infrastructure,Api,Tests}` (dependencies flow inward;
Infrastructure implements Application interfaces) · `src/angular` · `docs/` · `tools/`

**Where the rest lives.** `.claude/rules/backend.md` and `.claude/rules/frontend.md` load when you open
a matching file. Deep dives live in `docs/` (topic subfolders, `ls -R` it). Read
`docs/ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md` before any AI Studio work. After a feature, run the
`update-reference` skill.

---

## How to work here

> [!IMPORTANT]
> **AI Studio north-star — the world's #1 jewelry AI image tool.** Judge every AI Studio decision by
> the **quality of the generated image**, not by whether the pipeline runs.

> [!IMPORTANT]
> **Mobile-first.** The jeweler works from a phone at the counter, customer waiting. Build the 375 px
> layout first and widen it; a flow that needs a wide screen is broken. Verify at 375×667 before
> calling a screen done (`frontend.md` → **Mobile-first**).

- **Write it right, not patched.** Fix root causes; if the old shape is in the way, rewrite it.
  Improve what you pass through, pragmatically.
- **Verify, never assert.** No "this should work". Run the checks below and show the output.
  Run every test and probe yourself, never hand the user homework; fix real review minors in the same
  run (a skill's "defer minors" rule loses here). The closing report's open list holds only product
  decisions, each as one plain yes/no.
- **Judge against best practice, not convention.** A convention that is itself a smell (records under
  `Interfaces/`, a god-component, a type that wraps nothing, logic in an endpoint or template) gets
  fixed, not copied. Convention only breaks ties between equally correct options.
- **Don't blindly agree**, the user's own instructions included. Check the source, say the verdict,
  then act. Never delete an existing pattern until you've confirmed it isn't deliberate.
- **No premature abstraction.** Before adding a type, layer or marker, show the simple version is wrong.
- **A rule holds at every layer.** What the form, the validator and the domain call required, the table
  enforces too: `NOT NULL`, or a `CHECK` when it depends on another column
  (`CK_TrackedOrders_CancelReason`). A migration backfills old rows so the rule can be added, never
  leaves them to break it.
- Latest .NET 10 / C# 14 / Angular 22 idioms only. Business logic stays out of endpoints, components
  and templates. Raise real risks (tenant leaks, races, N+1), not theoretical ones.

**Check the live source before writing code** — training data is stale even for familiar tech:

| Area           | Source                                                                       |
| -------------- | ---------------------------------------------------------------------------- |
| .NET / EF / C# | `#context7` · `#microsoft-docs`                                              |
| Angular        | `angular-developer` skill (carries `#angular-cli` and `ng`)                  |
| PrimeNG        | `#primeng` MCP · `primeng:*` skills — majors break, so check `version` first |

The skills go stale: before each plan run `npx skills update` (they are pinned in `skills-lock.json`).
**Angular work, every time (sessions and every subagent brief):** load the `angular-developer` skill and read
the `references/` files that cover the task; ask the Angular CLI MCP (`get_best_practices` for this project's
version, `search_documentation` for an exact API) before writing; a new app starts from `angular-new-app`.
The skill is the guide, the MCP is the live check — use both. A review of Angular code checks it against
the same references.
**PrimeNG work, every time:** ask the `#primeng` MCP (`version`, `get_component`, `search`) and load the matching
`primeng:*` skill before writing PrimeNG code or a rule about PrimeNG; a rule names the version it was checked on.

## Never do

- **Never trust a client-supplied tenant ID** — read `ICurrentUser.TenantId` from the auth claims.
  `ICurrentUser` says who is asking and is for authorization; its `TenantId` is **null for
  SuperAdmin**. The data scope (`IDataScope`: `None`, `Tenant`, `Platform`) says whose rows a unit of
  work reads and writes: the tenant filter, the stamp on a new row and the cache key all take it, and
  a SuperAdmin's request runs in `Platform`, where it reads no tenant's rows unless it says
  `AcrossTenants()` (`docs/platform/TENANT-ISOLATION.md`). `ITenantScoped` refuses every caller
  without a tenant, so `TenantId!.Value` is safe behind it and nowhere else; a request that also
  declares `IOpenToSuperAdmin` admits a tenantless SuperAdmin, so null-check there and in anything not
  tenant-scoped. Backend FluentValidation is authoritative; frontend validation is UX.
- **Never hand-edit `src/angular/src/app/core/api/`** — Orval generates it with `clean: true`, so
  anything added there is wiped. Regenerate it yourself after a contract change; never ask the user to.
- **5122 and 4201 are the user's: use them if the work needs it, but leave them as you found
  them.** They start the backend (`dotnet watch`) and the frontend (`npm start`) from
  `Manage-KuyumSmart.ps1` and watch those tabs. When you stop one (by PID, command line read
  first), put it back when you are done — the same command with the same flags — confirm it
  answers, and say in the same message what you stopped and restored. Never leave a test build on
  5122 or the port empty: the user's own start then fails with "address already in use". Check
  the port first, another session may be on it; when 5122 is not needed, use another port
  (5123+, 4300+) and close it by PID.
- **Every Claude session shares one working tree.** Never switch or create a branch unasked, never
  leave anything staged in the real index. Commit through a private index (`GIT_INDEX_FILE` as a
  Windows path inside the git dir — `mktemp` under Git Bash writes to the REAL index), then reset
  the real index to the new HEAD for your paths.

---

## New feature checklist

Ordered — don't skip or reorder. Layer detail lives in the rules files.

1. `Domain/{Entity}/` — entity (correct base class), enums, `{Entity}Errors.cs`
2. `Infrastructure/Data/Configurations/{Entity}Configuration.cs`
3. `Application/Common/Interfaces/IApplicationDbContext.cs` — the `DbSet<{Entity}>`
4. The migration (command below)
5. `Application/{Entity}/{Operation}/` — Command/Query + Handler (one file), Validator (own file)
6. `Application/Common/CacheTags.cs` — the tag constant, if the query is cacheable
7. `Api/Endpoints/{Entity}.cs` — endpoint group with the right auth policy and module
8. **Localization, all 6 files:** `Api/Resources/Localization/AppTranslations.{tr,en,de}.json` +
   `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`
9. Regenerate the API client
10. `src/angular/src/app/features/{feature}/` — component + template + lazy route
11. Run the `update-reference` skill

---

## Commands

```powershell
.\Manage-KuyumSmart.ps1                # asks: 1 this machine · 2 + phone (tunnel) · 3 PROD here · 4 PROD migrations · 5/6 publish test/prod · 7 close leftovers
cd src/backend/Api && dotnet run       # backend → http://localhost:5122 (launch profile = Development)
cd src/angular && npm start               # frontend → http://localhost:4201, API at http://localhost:5122 directly
cd src/angular && npm run start:tunnel    # same, API via the tunnel (a phone)
```

**Done means** compiles clean, lints clean, backend tests green:

```powershell
dotnet build src/backend/Api       # whole graph via project refs
dotnet test src/backend/Tests      # Docker Desktop must run — without it ~250 SQL tests skip and the run still looks green
cd src/angular; npm run lint
cd src/angular; npm run build
```

A running backend locks `bin/` (MSB3027 — not a compile error). Build and test around it with
`--artifacts-path src/backend/Tests/bin/alt`; keep that path inside the repo, because the tests find
the repo root by walking up from their binaries.

**Regenerate the API client** — `cd src/angular && npm run api`, in a second terminal, once the
backend listens on 5122 (`preapi` refuses otherwise).

**Migrations** — from the repo root; `database update` targets the test database:

```bash
dotnet ef migrations add {Name} --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
dotnet ef migrations remove --project src/backend/Infrastructure --startup-project src/backend/Api
dotnet ef database update  --project src/backend/Infrastructure --startup-project src/backend/Api
```

**PROD gets migrations only through `Manage-KuyumSmart.ps1`: choice 4, or the question choice 6 asks once
its package is ready.** Both list what PROD lacks, flag any step that can lose data, and apply after you
type "PROD". Release order: `app_offline.htm` in → migrations → new files → `app_offline.htm` out.

**Publish** → `Manage-KuyumSmart.ps1` choice 5 (test site, `Development`) or 6 (prod, `Production`); it
uploads nothing and writes `app_offline.htm` beside the package, never inside it. How it works:
`src/backend/README.md` → Publish. **Never kill by process name** — another tool's `node`/`dotnet` (the
Angular CLI's `ng.js mcp`) would go with it; choice 7 closes what a run left going, found by port or script
and confirmed first.

---

## Environment & test data

**Config & API keys** → `src/backend/Api/.env` (git-ignored, loaded by DotNetEnv). Nested keys use
`__`, e.g. `ConnectionStrings__ProdConnection`.

**A local run writes to `KuyumSmartTest`.** `DatabaseServiceExtensions` uses `ProdConnection` only
when the environment is Production. Browser tests therefore create, record and cancel real data
there. Don't stub a flow, and don't stop to ask which database it is. With `npm run start:tunnel` the
session cookie lives on `api.kuyumsmart.com`, not `localhost`.
**That holds only under the launch profile.** `--no-launch-profile`, or the dll run without
`ASPNETCORE_ENVIRONMENT=Development`, boots Production against PROD (seeder and Hangfire included).
Check the log for `Hosting environment: Development` before sending any request.

**Browser-test login** → credentials are in the env (`.claude/settings.local.json`, git-ignored).
Read them, don't ask, and never commit them. There is one tenant and three roles:

| Env key                                     | Role           | Reaches                                                          |
| ------------------------------------------- | -------------- | ---------------------------------------------------------------- |
| `KUYUMSMART_TENANTADMIN_EMAIL`              | `TenantAdmin`  | everything in the tenant, incl. cost and profit                  |
| `KUYUMSMART_STOCKOFFICER_EMAIL`             | `StockOfficer` | store-scoped stock and transfers; cost yes (they type it), no profit |
| `KUYUMSMART_STORESTAFF_EMAIL`               | `StoreStaff`   | the counter; no cost or profit; its store's kasa, its own vaults |
| `KUYUMSMART_SUPERADMIN_EMAIL` / `_PASSWORD` | `SuperAdmin`   | `/platform` screens and impersonation                            |

The three tenant accounts share `KUYUMSMART_SHARED_PASSWORD`.

> **Verify anything withheld by role against the API, never the screen.** A hidden column is not a
> boundary — log in as `StoreStaff` and read the endpoint. A redaction is real only if what it hides
> cannot be rebuilt from what it leaves: `workmanship` + purity + weight *is* the cost.

Tenant-isolation tests need a second *tenant* account; a SuperAdmin does not stand in for one.

**Prod** → `app.kuyumsmart.com.tr`, a self-hosted Windows server, IIS in-process (ASP.NET Core serves
`wwwroot`), Cloudflare DNS-only. The Azure Web App the CI deploys to is a test site, not prod: it runs as `Staging` on
`KuyumSmartTest`, with background work off (`docs/platform/AZURE-TEST-SITE.md`). It is not the
hand-uploaded `Development` package that `Manage-KuyumSmart.ps1` choice 5 builds.
