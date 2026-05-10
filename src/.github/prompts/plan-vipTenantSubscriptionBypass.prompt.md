# Plan: VIP Tenant — Subscription Bypass

## Overview

VIP tenants are flagged on the `Tenant` entity (`IsVip`). When VIP, subscription enforcement is bypassed in middleware (tenant can use everything), but actual subscription status is still computed and visible. SuperAdmin toggles VIP via a dedicated command. Frontend shows VIP badge in platform tenant list.

---

## Phase 1 — Domain + EF

1. `backend/Domain/Tenants/Tenant.cs` — add `public bool IsVip { get; set; }` (default false). No base class change needed.
2. `backend/Infrastructure/Data/Configurations/TenantConfiguration.cs` — no extra config needed (bool not-null, EF defaults false).
3. Run migration from repo root (`src/`):
   `dotnet ef migrations add AddVipToTenant --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations`

## Phase 2 — Status Service

4. `backend/Application/Common/Interfaces/ISubscriptionStatusService.cs` — add `Task InvalidateAsync(int tenantId, CancellationToken ct)` to interface.
5. `backend/Infrastructure/Configuration/CachedSubscriptionStatusService.cs` (or wherever it lives) — in `FetchFromDatabaseAsync`, join/fetch `Tenant.IsVip` and include in returned `SubscriptionStatusDto`. Implement `InvalidateAsync` as `await cache.RemoveAsync(cacheKey, ct)`.
6. `backend/Application/Common/DTOs/SubscriptionStatusDto.cs` (or wherever defined) — add `bool IsVip { get; init; }`.

## Phase 3 — Middleware

7. `backend/Api/Middleware/SubscriptionStatusMiddleware.cs`:
   - In `AppendCustomHeaders`: add `X-Is-Vip: true/false` header.
   - In enforcement: before calling `EnforceAccessPolicyAsync`, check `if (status.IsVip) { await next(context); return; }`. Still appends headers.

## Phase 4 — Application Layer (Tenant CRUD)

8. `backend/Application/Tenants/SetVip/SetTenantVipCommand.cs` — new `ICommand, ITenantScoped? No — this is SuperAdmin not tenant-scoped`. Actually: `record SetTenantVipCommand(int TenantId, bool IsVip) : ICommand`. SuperAdmin only.
9. `SetTenantVipCommandHandler` — load tenant, set `IsVip`, save, call `statusService.InvalidateAsync(tenantId)`.
10. `SetTenantVipCommandValidator.cs` — validate TenantId > 0.
11. `backend/Application/Tenants/GetAll/TenantDto.cs` — add `bool IsVip { get; init; }`.
12. `backend/Application/Tenants/GetAll/GetAllTenantsQuery.cs` — map `IsVip` in the DTO projection.
13. `backend/Application/Subscriptions/Common/SubscriptionDetailDto.cs` — add `bool IsVip { get; init; }`.
14. `backend/Application/Subscriptions/GetByTenant/GetSubscriptionByTenantQuery.cs` — populate `IsVip` from tenant in the DTO.

## Phase 5 — API Endpoint

15. `backend/Api/Endpoints/Admin/Tenants.cs` — add `PUT /{id}/vip` endpoint, `SuperAdminPolicy`.

## Phase 6 — Localization (6 files)

16. `backend/Api/Resources/Localization/AppTranslations.tr.json` — add `Tenant.SetVip.*` error keys
17. `backend/Api/Resources/Localization/AppTranslations.en.json` — same
18. `backend/Api/Resources/Localization/AppTranslations.de.json` — same
19. `angular/public/assets/i18n/tr-TR.json` — add `tenantList.isVip`, `tenantList.setVip`, `tenantList.removeVip`, `subscription.vipBadge`, `subscription.vipBypass`
20. `angular/public/assets/i18n/en-US.json` — same
21. `angular/public/assets/i18n/de-DE.json` — same

## Phase 7 — Documentation

22. `docs/SUBSCRIPTION-BILLING-SYSTEM.md` — update the following sections:
    - **Design Principles** table: add `VIP Bypass` row
    - **Status Computation** decision flow: add note "0. Tenant.IsVip = true → middleware enforces Full access regardless of computed status"
    - **Access Control & Middleware** section: add VIP bypass behavior — "VIP tenants bypass ALL enforcement checks. Status is still computed and returned in headers/DTOs but is never enforced."
    - **API Endpoints** table: add `PUT /api/tenants/{id}/vip` row
    - **Important note:** `CancelAtPeriodEnd` does NOT stop a VIP tenant — only removing `IsVip` restores enforcement. This behavior must be explicitly documented.

## Phase 8 — Frontend (after NSwag regeneration)

23. Regenerate NSwag: `dotnet run` (Terminal 1) → `npm run nswag` (Terminal 2)
24. `subscriptionStatusInterceptor` — parse `X-Is-Vip` header, pass to store.
25. `SubscriptionStore` — add `isVip` signal (fed from header).
26. `subscription-banner` — `@if (!isVip())`: banner is NEVER shown for VIP tenants.
27. Platform tenant list (`tenants.ts` + `.html`) — VIP badge column + toggle button (`PUT /{id}/vip`).
28. Subscription view (`subscription-view.ts` + `.html`) — VIP badge next to status + "VIP: erişim kısıtlanmıyor" note.
    - Real `CurrentStatus` (Inactive etc.) is still shown — comes from `SubscriptionDetailDto`, middleware does not touch response body.
    - TenantAdmin sees real status on this screen but no banner.
    - VIP badge answers "why do they still have access".

## Verification

1. Insert a VIP tenant (or toggle via UI), make its subscription Inactive → still gets `AccessLevel=Full` in middleware, no restriction.
2. Unset VIP → subscription enforcement resumes normally.
3. `subscription:status:{tenantId}` cache is invalidated on VIP change (confirm with Redis/log).
4. Platform tenant list shows VIP badge.
5. Subscription view shows VIP indicator.
6. `X-Is-Vip: true` header present in API responses for VIP tenants.
7. Angular banner suppressed for VIP tenants with bad subscription status.
8. `dotnet build backend/KuyumSmart.slnx -nologo` → exit 0
9. `npm run lint && npm run build` (from angular/) → exit 0

## Decisions

- **`IsVip` on `Tenant`**: cleanest location, not on `Subscription` (VIP is a business relationship, not billing state)
- **Dedicated `SetTenantVipCommand`**: cleaner than adding to `UpdateTenantCommand` — auditable single-purpose operation
- **Access level kept realistic**: `AccessLevel` in `SubscriptionDetailDto` still shows real status; VIP only bypasses enforcement in middleware. Frontend knows via `X-Is-Vip` header.
- **Cache invalidation via `ISubscriptionStatusService.InvalidateAsync`**: keeps Application layer decoupled from HybridCache internals
- **SuperAdmin-only**: `PUT /api/tenants/{id}/vip` uses `SuperAdminPolicy`

## Out of Scope

- Time-limited VIP expiry (user said "until I cancel" — no date)
- VIP visible to the tenant themselves (user said they want to see it in reports = platform view)
- Product reports showing VIP status (TenantReportDto is product-only)
