# KuyumSmart — AI Coding Agent Instructions

**Multi-tenant SaaS** jewelry store management: stores upload product images,
generate AI-enhanced visuals, create marketing content, and publish to social
media. B2B — multiple stores share one instance with strict tenant isolation.

**Stack:** .NET 10 (Minimal API, EF Core, MediatR, Mapster) + Angular 22
(standalone, PrimeNG, Tailwind v4) + NSwag.

## Layered instructions

This core file loads every session. Deep, area-specific guidance lives in
path-scoped rules that load **only** when you open matching files:

- **`.claude/rules/backend.md`** → `src/backend/**` (Domain, Application, Infrastructure, API layers; Result pattern, EF, caching, auth policies, conventions)
- **`.claude/rules/frontend.md`** → `src/angular/**` (KuyumSmart-specific: TableState, CoreContext, i18n, styling, NSwag — Angular-generic guidance comes from the `angular-developer` skill)

When a task spans both, both load. Read the relevant rule file before writing code in that area.

---

## Superpowers Skills — MANDATORY

**You MUST invoke the `using-superpowers` skill at the very start of every conversation, before anything else.**

If there is even a 1% chance a skill applies to what you are doing, you MUST invoke it via the `skill` tool. This is not optional. Do not rationalize skipping it.

Invoke skills **before** any response, exploration, clarification, or code change. Skills tell you HOW to approach the task — read them before you act.

---

## Agent Rules

> [!IMPORTANT]
> **North-star — the world's #1 jewelry AI image tool.** Every AI Studio decision is judged on the **quality of the generated image**, not just whether the pipeline runs or the code compiles. When output quality and convenience collide, output quality wins — a feature that "works" but yields mediocre images has missed the bar. This is the product goal the rules below serve.

> [!IMPORTANT]
> **Write it right, not patched.** Every change — feature, fix, or refactor — is authored from scratch: elegant, modern, best-practice, KISS. Never stack a band-aid or workaround onto existing code — fix the **root cause**. Whatever serves the north-star wins: if the old shape is in the way, tear it down and rewrite it clean — a method, a component, or the whole file. Patch accretion rots the code and drags the product below best-in-class; a green pipeline is not the goal, best-in-class code is.

**Before touching anything, use the relevant MCP servers — your training data is stale and frameworks change, even for familiar tech:**

- **Always:** #context7 and #microsoft-docs
- **Frontend involved:** invoke the `angular-developer` skill (it carries the official Angular guidance, incl. the #angular-cli MCP and `ng` usage) and use #primeng for PrimeNG. KuyumSmart-specific patterns → `.claude/rules/frontend.md`

- Use the latest .NET 10 / C# 14 / Angular 22 features — no deprecated constructs or legacy patterns.
- Cover error handling, edge cases, race conditions, and security — but only realistic, high-impact concerns, not theoretical ones.
- Apply SOLID, KISS, DRY **pragmatically** — when a principle fights simplicity, explain the trade-off.
- Improve beneficial things you encounter in existing code, even pre-existing — pragmatic, not dogmatic.
- **Convention is never a justification for a smell** — backend _and_ frontend alike. When asked whether something is the right approach, judge it against real best practice for that stack first — backend via `#context7` + `#microsoft-docs` (.NET / clean-architecture), frontend via the `angular-developer` skill + `#primeng` (and `.claude/rules/frontend.md`) — give the honest verdict, then act on it: move, rename, split, or delete files as needed and verify with a build/lint. If an existing convention is itself wrong (a misnamed folder like records/enums under `Interfaces/`, a leaky abstraction, a god-file or god-component, a type/wrapper that wraps nothing, business logic sitting in a controller or a template), fix the convention rather than perpetuate it. Cite an existing convention **only** as a tiebreaker between two equally-correct options — never to defend a smell.
- Don't blindly agree — some proposals are wrong, **including the user's own instructions to add, change, or undo something.** Before applying such a change, verify it against the authoritative source first (`#microsoft-docs` for .NET/EF, the `angular-developer` skill + `#primeng` for frontend) — never blind-apply a suggestion, and never delete an existing pattern assuming it's wrong until you've confirmed it isn't deliberate/documented. Lead with what the source says, then act. For major decisions, weigh pros/cons and suggest alternatives.
- Never say "this should work" or "you may need to adjust" — verify it (see **Build, Run & Verify**).
- Keep business logic out of controllers and UI components. Composition over inheritance. Avoid premature abstraction.

---

## Architecture

```
Domain/         → Entities, Result types, base classes (no dependencies)
Application/    → CQRS handlers (MediatR), DTOs, interfaces, pipeline behaviors
Infrastructure/ → EF Core, authentication, caching, external services
Api/            → Minimal API endpoints, extensions, global exception handling
```

Dependencies flow inward: Api → Application → Domain. Infrastructure implements Application interfaces.

---

## New Feature Checklist

Ordered — don't skip or reorder. Layer-specific detail → `.claude/rules/backend.md` and `frontend.md`.

1. `Domain/{Entity}/` — Entity (inherit correct base), Enums, `{Entity}Errors.cs`
2. `Infrastructure/Data/Configurations/{Entity}Configuration.cs` — `IEntityTypeConfiguration<T>`
3. `IApplicationDbContext.cs` — add `DbSet<{Entity}>`
4. Add migration (commands → `.claude/rules/backend.md` § Migrations)
5. `Application/{Entity}/{Operation}/` — Command/Query + Handler (same file), Validator (separate file)
6. `Application/Common/CacheTags.cs` — add tag constant if the query is cacheable
7. `Api/Endpoints/{Entity}.cs` — endpoint group with correct auth policy
8. **Localization — all 6 files:** `AppTranslations.{tr|en|de}.json` (backend) + `i18n/{tr-TR|en-US|de-DE}.json` (frontend)
9. Regenerate NSwag client (→ **API Client Regeneration** below)
10. `src/angular/src/app/features/{feature}/` — component + template + route
11. **Run the `update-reference` skill** to keep `docs/` in sync

---

## Build, Run & Verify

```powershell
.\StartKuyumSmart.ps1             # Full stack (Angular + .NET + Cloudflare Tunnel)
cd src/backend/Api && dotnet run  # http://localhost:5122
cd src/angular && npm start       # http://localhost:4201
```

**Verify before claiming done** (run from repo root) — the bar is "compiles clean + lints clean + backend tests green":

```powershell
dotnet build src/backend/Api           # backend: zero errors (builds whole graph via project refs)
dotnet test src/backend/Tests          # backend: unit tests green
cd src/angular; npm run lint           # frontend: no new warnings
cd src/angular; npm run build          # frontend: prod build must succeed
```

### API Client Regeneration

`api-client.ts` is the NSwag-generated client from the backend OpenAPI spec — the source of truth. **Never edit it manually.** Regenerate after backend changes — **the coding agent does this autonomously, never asks the user to do it.** Two background terminals are needed (`npm run nswag` in the same terminal as `dotnet run` kills the backend):

```powershell
# Terminal 1 — run in background, wait for "Now listening on: http://localhost:5122"
cd src/backend/Api && dotnet run

# Terminal 2 — run after backend is ready
cd src/angular && npm run nswag
```

---

## Security

- Defense in depth, least privilege, validate **all** inputs on both ends (backend FluentValidation is authoritative — never trust the frontend alone).
- Never trust a client-provided tenant ID — always use `ICurrentUser.TenantId` from auth claims. It is **null for SuperAdmin** — null-check before use (`TenantId!.Value` only when `ITenantScoped` guarantees it).
- Audit logs must include tenant context.

**Auth:** ASP.NET Core Identity, cookie-based (`.KuyumSmart.Auth`, 7-day sliding). SecurityStamp revalidated every 5 min (password/role changes propagate fast). Cookies: dev `SameSite=None; Secure`, prod `SameSite=Lax`; frontend sends `withCredentials: true`. SuperAdmin impersonation via runtime claim, preserved across SecurityStamp revalidation. Detail: `docs/COOKIE-AUTH-MIGRATION.md`, `docs/IMPERSONATION.md`.

---

## Subscription System

Each tenant has one `Subscription` bound to a DB-driven `SubscriptionPlan` (per-seat pricing, `TenantModules` flag-based gating). Use `ISubscriptionLimitService` for numeric limits, `subscription.GetEffectiveModules()` for module gating. Status (`Active`/`Overdue`/`Suspended`/`Inactive`) is computed at runtime — never stored — and enforced by `SubscriptionStatusMiddleware`. Full reference → **[docs/SUBSCRIPTION-BILLING-SYSTEM.md](../docs/SUBSCRIPTION-BILLING-SYSTEM.md)**.

---

## Documentation Reference

Deep-dive docs in `docs/` — prefer linking over duplicating.

| Doc                                                                            | Covers                                                                                                                                                                                                                                                                                                               |
| ------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| [PROJECT-PLAN-REFERENCE.md](../docs/PROJECT-PLAN-REFERENCE.md)                 | Full system reference: entities, endpoints, pricing, image management, label generation, lifecycle, public access                                                                                                                                                                                                    |
| [AI-STUDIO-SYSTEM.md](../docs/AI-STUDIO-SYSTEM.md)                             | AI Studio canonical reference: credit wallet, render pipeline, scene catalog/channels/composer, library/export, fal.ai provider, out-of-scope decisions, commercial model rationale & AI+ vision                                                                                                                     |
| [AI-JEWELRY-IMAGE-PLAYBOOK.md](../docs/AI-JEWELRY-IMAGE-PLAYBOOK.md)           | Reference/standard for AI jewelry image generation — model selection (benchmark rankings + live fal pricing), input-capture guide, and the creative standard (product-type presentation, framing×type matrix, SceneFamily scene model, two-mode variation, identity locks). The AI Studio system is built against it |
| [CACHE-SYSTEM.md](../docs/CACHE-SYSTEM.md)                                     | Cache architecture, tag registry, invalidation patterns, known gaps                                                                                                                                                                                                                                                  |
| [DESIGN-SYSTEM.md](../docs/DESIGN-SYSTEM.md)                                   | UI tokens, component patterns, error/empty state standards                                                                                                                                                                                                                                                           |
| [SUBSCRIPTION-BILLING-SYSTEM.md](../docs/SUBSCRIPTION-BILLING-SYSTEM.md)       | Plans, access levels, billing lifecycle                                                                                                                                                                                                                                                                              |
| [COOKIE-AUTH-MIGRATION.md](../docs/COOKIE-AUTH-MIGRATION.md)                   | Cookie auth architecture, SameSite behavior, CSRF rationale, identity endpoint flow, logout mechanism                                                                                                                                                                                                                |
| [CROSS-TAB-AUTH-SYNC.md](../docs/CROSS-TAB-AUTH-SYNC.md)                       | Cross-tab auth state sync via `BroadcastChannel` (login/logout/impersonation propagation)                                                                                                                                                                                                                            |
| [INVENTORY-SCAN.md](../docs/INVENTORY-SCAN.md)                                 | RFID + QR inventory scan workflows, API endpoints, snapshot logic, StateChanged handling                                                                                                                                                                                                                             |
| [RFID-DEVICE-PRODUCT-IMAGE.md](../docs/RFID-DEVICE-PRODUCT-IMAGE.md)           | Hand-off brief for the Android RFID terminal team/agent: how to show a product photo from a scanned tag (EPC → ShortCode → image endpoint), contract, caching, rate limits                                                                                                                                           |
| [IMPERSONATION.md](../docs/IMPERSONATION.md)                                   | SuperAdmin impersonation flow and session semantics                                                                                                                                                                                                                                                                  |
| [CONCURRENT-SESSION-LIMIT.md](../docs/CONCURRENT-SESSION-LIMIT.md)             | Single active session per user (last-login-wins)                                                                                                                                                                                                                                                                     |
| [EF-GLOBAL-QUERY-FILTER-WARNING.md](../docs/EF-GLOBAL-QUERY-FILTER-WARNING.md) | EF Core global query filter + required navigation warning and mitigation                                                                                                                                                                                                                                             |
| [I18N-GUIDE.md](../docs/I18N-GUIDE.md)                                         | Transloco setup, pluralization, lazy loading                                                                                                                                                                                                                                                                         |
| [IMAGE-MANAGEMENT.md](../docs/IMAGE-MANAGEMENT.md)                             | Image pipeline, frontend compression, size variants, CloudFront CDN, S3 keys, orphan tracking                                                                                                                                                                                                                        |
| [ZPL.md](../docs/ZPL.md)                                                       | Zebra ZD621R RFID label printing: ZPL templates, hardware integration                                                                                                                                                                                                                                                |
| [SSE-SCALING.md](../docs/SSE-SCALING.md)                                       | SSE real-time push architecture, multi-instance scaling strategies (sticky sessions vs Redis Pub/Sub)                                                                                                                                                                                                                |
| [TRANSFER-REQUESTS.md](../docs/TRANSFER-REQUESTS.md)                           | Inter-store transfer workflow: entities, approval flow, SSE notifications, auth model, DTOs, cache strategy                                                                                                                                                                                                          |
| [PRICING-MODES.md](../docs/PRICING-MODES.md)                                   | GramBased & FixedCost pricing modes, karat-to-fineness constants, mode-transition rules, confidential field access                                                                                                                                                                                                   |
| [NSWAG-CLIENT.md](../docs/NSWAG-CLIENT.md)                                     | NSwag TypeScript client generation: tag → client mapping, config reference, date/nullable handling                                                                                                                                                                                                                   |
| [PWA-SETUP.md](../docs/PWA-SETUP.md)                                           | Manifest-only PWA setup, icon set, why no Service Worker                                                                                                                                                                                                                                                             |
| [KUYUMSMART-CONTEXT.md](../docs/KUYUMSMART-CONTEXT.md)                         | Product/marketing context for content generation: what KuyumSmart is, audience, brand tone, feature→benefit map                                                                                                                                                                                                      |

---

**Target:** .NET 10 / C# 14 / Angular 22 | **Updated:** June 2026 (rev 10 — split into path-scoped rules)
