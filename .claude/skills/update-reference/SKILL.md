---
name: update-reference
description: Updates PROJECT-PLAN-REFERENCE.md and relevant specialist docs under docs/ whenever a new feature is added to KuyumSmart. Invoke this skill immediately after implementing any new domain entity, CQRS handler, API endpoint group, infrastructure service, or frontend feature/component. Also use when completing the "New Feature Checklist" from the coding instructions, when running migrations for new entities, or when any new NuGet/npm package is added. If the user says "update the reference", "sync the docs", "document this feature", or "add this to the reference", this skill should run. Do not skip this skill after implementing features — keeping the reference accurate is critical for future coding sessions.
---

# Update Reference Skill

This skill keeps `docs/PROJECT-PLAN-REFERENCE.md` accurate after new features are added to KuyumSmart. The file is the authoritative architectural reference and must reflect the live codebase at all times.

## Files to Maintain

All documentation lives in `docs/`. Two types of files need updating:

### 1. `PROJECT-PLAN-REFERENCE.md` (always)

The top-level architectural overview. Every new feature touches this file.

### 2. Specialist docs (when relevant)

Each specialist doc owns a specific subsystem in depth. Update the relevant one(s) when a feature touches that subsystem:

| File                                | Update when...                                                            |
| ----------------------------------- | ------------------------------------------------------------------------- |
| `AI-STUDIO-SYSTEM.md`               | AI Studio credit wallet, render pipeline, scene catalog, composer, library/export changed |
| `AI-JEWELRY-IMAGE-PLAYBOOK.md`      | AI image generation standard: model selection, prompt recipe, creative rules changed |
| `CACHE-SYSTEM.md`                   | New cacheable query or `CacheTags` constant added                         |
| `SUBSCRIPTION-BILLING-SYSTEM.md`    | Subscription plans, limits, billing logic, or `TenantModules` changed     |
| `INVENTORY-SCAN.md`                 | `InventoryStock` / RFID or QR scan workflow changed                       |
| `DESIGN-SYSTEM.md`                  | New shared UI pattern, token, component layout rule added                 |
| `I18N-GUIDE.md`                     | i18n setup, language detection, or `injectT()` behavior changed           |
| `PRICING-MODES.md`                  | `GramBased`/`FixedCost` pricing, `PricingMode` enum, or karat constants changed |
| `IMAGE-MANAGEMENT.md`               | Image pipeline, size variants, S3 keys, or CloudFront signed URLs changed |
| `COOKIE-AUTH-MIGRATION.md`          | Cookie auth, SameSite, CSRF policy, identity endpoint, or logout flow changed |
| `IMPERSONATION.md`                  | SuperAdmin impersonation flow changed                                     |
| `CONCURRENT-SESSION-LIMIT.md`       | Session version logic or last-login-wins behavior changed                 |
| `API-CLIENT.md`                     | Orval config, generated client structure, or tag → service mapping changed |
| `EF-GLOBAL-QUERY-FILTER-WARNING.md` | EF query filter edge cases or soft-delete filter logic changed            |
| `PWA-SETUP.md`                      | PWA manifest, icons, or service worker policy changed                     |
| `CROSS-TAB-AUTH-SYNC.md`            | Cross-tab auth sync (`BroadcastChannel`) changed                          |
| `SSE-SCALING.md`                    | SSE push architecture or scaling strategy changed                         |
| `TRANSFER-REQUESTS.md`              | Inter-store transfer workflow changed                                     |
| `ZPL.md`                            | ZPL label generation added or changed                                     |
| `KUYUMSMART-CONTEXT.md`             | Product positioning, brand tone, or customer-facing feature set changed   |

**Rule:** `PROJECT-PLAN-REFERENCE.md` always gets updated. Specialist docs only when their area is directly touched. If something is genuinely new and doesn't fit any existing specialist doc, document it fully in `PROJECT-PLAN-REFERENCE.md` instead.

Always work from the repository root.

## Step 1 — Understand What Changed

Before touching the file, gather facts from the actual code. Do NOT rely on the user's description alone — read the source.

**If git changes are available**, run:

```bash
git --no-pager diff --name-only HEAD
git --no-pager diff --stat HEAD
```

Then read the relevant new/changed files to understand their exact shape.

**If the user describes a specific feature**, locate the files yourself:

- New entity → `src/backend/Domain/{EntityName}/`
- New handlers → `src/backend/Application/{EntityName}/`
- New endpoints → `src/backend/Api/Endpoints/{EntityName}.cs`
- New EF config → `src/backend/Infrastructure/Data/Configurations/`
- New frontend feature → `src/angular/src/app/features/{featureName}/`
- New infrastructure service → `src/backend/Infrastructure/Services/`

Read the actual files before writing anything. Accuracy matters — wrong field names or missing routes erode trust in the reference.

## Step 2 — Map Changes to Docs

Use this table to decide which files and sections need updating:

| What was added/changed          | Reference section(s) to update                                               |
| ------------------------------- | ---------------------------------------------------------------------------- |
| New domain entity class         | **Domain Layer** → add entity subsection with fields, navigation, base class |
| New enum                        | **Domain Layer** → add to the relevant entity or create its own subsection   |
| New CQRS Query handler          | **Application Layer** → Queries table for the feature                        |
| New CQRS Command handler        | **Application Layer** → Commands table for the feature                       |
| New DTO class                   | **Application Layer** → DTOs table for the feature                           |
| New API endpoint group          | **API Endpoints** → add new endpoint group table                             |
| Routes added to existing group  | **API Endpoints** → update the existing table                                |
| New infrastructure service      | **Infrastructure Services** → add subsection                                 |
| New NuGet package               | **Technology Stack** → Backend table                                         |
| New npm package                 | **Technology Stack** → Frontend table                                        |
| New Angular feature/component   | **Frontend** → Directory Structure, Routes                                   |
| New `ITenantEntity` implementer | **Domain Layer** → Core Interfaces table (ISoftDeletable, ITenantEntity row) |
| New cacheable query             | **Caching Strategy** section (if present)                                    |
| New configuration option        | **Infrastructure Services** → Configuration section                          |

A single feature typically touches **multiple sections across multiple files** (entity + handlers + endpoints + frontend in `PROJECT-PLAN-REFERENCE.md`, plus a specialist doc like `CACHE-SYSTEM.md` or `SUBSCRIPTION-BILLING-SYSTEM.md`). Update all of them in one pass.

## Step 3 — Write the Updates

### Rules for editing

**Preserve the document structure.** The ToC links use markdown anchors — do not rename sections or change heading levels.

**Use the existing style.** Every section has an established style (tables, bullet lists, code blocks). Match it exactly. Do not introduce new formatting patterns.

**Be precise.** For endpoint tables, include Method, Route, Auth policy, and Return type. For entity tables, include field name, type, and purpose. For handler tables, include handler name, return type, and a brief "Notes" column.

**Update the "Last Updated" date** at the top of the file to today's date (use the date from the current context).

**Update the Table of Contents** if you add a new top-level section. Do not add new ToC entries for subsections — those are navigated by scrolling.

**When adding a new entity:**

- State what base class it inherits
- State which interfaces it implements (`ITenantEntity`, `ISoftDeletable`, etc.)
- List all domain fields with types (not EF mapping details)
- List navigation properties

**When adding new handlers:**

- If this is the first feature with handlers, create a new subsection like `### {Feature} Handlers` inside Application Layer
- Use the same two-table format: Queries table + Commands table
- If only commands or only queries exist, use only that table

**When adding new endpoints:**

- Add a new row to the "Other Endpoint Groups" table if it's a new group with a brief summary
- OR add a new table section like `### {Feature} (\`/api/{feature}\`)` if there are many routes worth detailing
- Include the auth policy (Anonymous, Required, TenantAdmin, TenantAdminOrSuperAdmin, SuperAdmin)

**When adding new frontend features:**

- Update the directory structure tree (add the new folder under `features/` or `shared/`)
- Add routes to the Routes section

### What NOT to add

- Do not add EF Core configuration details (column types, indexes) — those belong in the code
- Do not add implementation details that change frequently (specific method bodies, internal helper logic)
- Do not add speculative or "planned" content — only document what is actually implemented
- Do not duplicate content that is already covered by a separate `docs/` file; instead add a `> For X, see [FILENAME.md](FILENAME.md)` callout like the existing ones

## Step 4 — Verify

After making edits, do a final check:

1. Read back every section you changed and confirm it matches the actual code
2. Verify that any new entity or handler name matches the exact class name in the source
3. Confirm that route strings match the `EndpointGroupBase` implementation exactly
4. Confirm the "Last Updated" date was updated in `PROJECT-PLAN-REFERENCE.md`
5. For each specialist doc updated: confirm the change is accurate and consistent with the code — do not leave stale information from the old state of the subsystem

## Reference: Document Structure

The file has these top-level sections (in order):

1. Terminology
2. Technology Stack
3. Architecture Overview
4. Domain Layer
5. Application Layer
6. Infrastructure Services
7. API Endpoints
8. Frontend
9. Pricing System
10. Image Management (S3)
11. Label Generation
12. Product Lifecycle & Trash
13. Public Product Access
14. Multi-Tenancy & Data Isolation
15. Authentication & Security
16. Impersonation
17. Caching Strategy
18. Build & Run
19. Future Considerations

Most new features touch sections 4 (Domain), 5 (Application), 7 (API Endpoints), and 8 (Frontend). Infrastructure-only changes touch section 6.

## Reference: Existing Entity Coverage

The following entities are already documented. **Do not re-document them** — only amend if their fields or behavior changed:

`Product`, `ProductImage`, `ProductState`, `Category`, `TenantCategorySetting`, `Tenant`, `TenantSettings`, `Store`, `ExchangeRate`, `Subscription`, `SubscriptionPeriod`, `Payment`, `OrphanedS3Image`

Any entity not in this list is new and needs a new subsection.

## Example: Adding a New Entity + Handlers + Endpoints

Suppose a `Notification` entity was added. Here is the expected workflow:

1. Read `src/backend/Domain/Notifications/Notification.cs` — note base class, interfaces, fields
2. Read `src/backend/Application/Notifications/` — list all Query and Command handlers
3. Read `src/backend/Api/Endpoints/Notifications.cs` — list all routes, methods, auth policies
4. In **Domain Layer**: add a `### Notification Entity` subsection after the last entity subsection
5. In **Application Layer**: add a `### Notification Handlers` subsection with Queries and Commands tables
6. In **API Endpoints**: add a new row to "Other Endpoint Groups" table or a full table if routes warrant it
7. In **Frontend** (if applicable): update directory tree and routes
8. Update the "Last Updated" date
