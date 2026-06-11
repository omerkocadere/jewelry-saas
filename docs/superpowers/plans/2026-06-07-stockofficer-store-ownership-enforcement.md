# StockOfficer Store Ownership Enforcement Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Enforce that StockOfficer users can only operate on products belonging to their assigned store — in the three CanManageStore handlers that currently lack this check, and on the frontend label-printing buttons.

**Architecture:** Three backend handlers (`RestoreProductCommandHandler`, `GenerateProductLabelsPdfCommandHandler`, `GenerateProductLabelsZplCommandHandler`) each receive an `ICurrentUser` and gain an early-return guard matching the existing pattern. On the frontend, a new `canPrintLabels` computed signal drives a disabled state and tooltip on both label-print buttons in the product list.

**Tech Stack:** .NET 10 / C# 14 (MediatR CQRS), Angular 22 (signals, Transloco i18n), PrimeNG p-button + pTooltip.

---

## File Map

**Backend — modify only:**
- `src/backend/Application/Products/RestoreProduct/RestoreProductCommand.cs` — inject `ICurrentUser`, add store guard
- `src/backend/Application/Products/GenerateProductLabelsPdf/GenerateProductLabelsPdfCommand.cs` — add store guard
- `src/backend/Application/Products/GenerateProductLabelsZpl/GenerateProductLabelsZplCommand.cs` — add store guard

**Frontend — modify only:**
- `src/angular/public/assets/i18n/tr-TR.json` — add `labels.ownStoreOnly`
- `src/angular/public/assets/i18n/en-US.json` — add `labels.ownStoreOnly`
- `src/angular/public/assets/i18n/de-DE.json` — add `labels.ownStoreOnly`
- `src/angular/src/app/features/products/product-list/product-list.ts` — add `canPrintLabels` computed
- `src/angular/src/app/features/products/product-list/product-list.html` — update both label buttons

---

## Task 1: Backend — RestoreProduct: add ICurrentUser injection + store guard

**Files:**
- Modify: `src/backend/Application/Products/RestoreProduct/RestoreProductCommand.cs`

The handler currently has no `ICurrentUser` injection. The store guard must come after the not-found check (so `product.StoreId` is accessible) but before the retention check.

- [ ] **Step 1: Inject ICurrentUser and add guard**

Replace the constructor and the null-check block. The full handler becomes:

```csharp
internal sealed class RestoreProductCommandHandler(
    IApplicationDbContext context,
    ICacheService cacheService,
    TimeProvider timeProvider,
    ICurrentUser currentUser          // ← added
) : ICommandHandler<RestoreProductCommand>
{
    public async Task<Result> Handle(RestoreProductCommand request, CancellationToken cancellationToken)
    {
        // Global tenant filter scopes results to the calling user's tenant automatically.
        var product = await context
            .Products.Where(p => p.Id == request.Id && p.State == ProductState.Deleted)
            .FirstOrDefaultAsync(cancellationToken);

        // Single error: Product not found in trash (covers all error cases)
        if (product is null)
        {
            return Result.Failure(ProductErrors.RestoreNotInTrash(request.Id));
        }

        // StockOfficer may only restore products belonging to their assigned store.
        if (currentUser.IsStockOfficer && product.StoreId != currentUser.StoreId)
            return Result.Failure(ProductErrors.StoreForbidden);

        // Check 30-day retention period using TrashedAt (not DeletedAt)
        // TrashedAt = when moved to trash, DeletedAt = when permanently deleted
        if (product.TrashedAt.HasValue)
        {
            var retentionPeriod = TimeSpan.FromDays(30);
            var trashedAge = timeProvider.GetUtcNow() - product.TrashedAt.Value;

            if (trashedAge > retentionPeriod)
            {
                return Result.Failure(ProductErrors.RestorePeriodExpired(request.Id));
            }
        }

        // Restore: Set to Draft so user can review before activating
        product.State = ProductState.Draft;
        product.TrashedAt = null;

        await context.SaveChangesAsync(cancellationToken);

        // Invalidate the product's tenant cache directly using product.TenantId.
        // ICacheInvalidatingBehaviour is NOT used here because it derives TenantId from
        // the current user — which is null for SuperAdmin, causing invalidation to be skipped.
        await cacheService.RemoveByTagAsync(
            CacheTags.ForTenant(product.TenantId, CacheTags.TenantReport),
            cancellationToken
        );

        return Result.Success();
    }
}
```

- [ ] **Step 2: Build to confirm no errors**

```powershell
cd src/backend/Api && dotnet build --no-restore -v q 2>&1 | Select-String -Pattern "error|warning" | Select-Object -First 20
```

Expected: zero `error` lines.

---

## Task 2: Backend — GenerateProductLabelsPdf: add store guard

**Files:**
- Modify: `src/backend/Application/Products/GenerateProductLabelsPdf/GenerateProductLabelsPdfCommand.cs`

`ICurrentUser currentUser` is already injected. Add the guard after the missing-ID check (after line ~41 in current file), before the ordering/rehydration block.

- [ ] **Step 1: Add store guard after missing-ID check**

In `GenerateProductLabelsPdfCommandHandler.Handle`, after this block:
```csharp
var missingId = request.ProductIds.FirstOrDefault(id => !productIdSet.Contains(id));
if (missingId != default)
{
    return Result.Failure<byte[]>(ProductErrors.NotFound(missingId));
}
```

Add immediately after:
```csharp
        // StockOfficer may only generate labels for products belonging to their assigned store.
        if (currentUser.IsStockOfficer && products.Any(p => p.StoreId != currentUser.StoreId!.Value))
            return Result.Failure<byte[]>(ProductErrors.StoreForbidden);
```

- [ ] **Step 2: Build to confirm no errors**

```powershell
cd src/backend/Api && dotnet build --no-restore -v q 2>&1 | Select-String -Pattern "error|warning" | Select-Object -First 20
```

Expected: zero `error` lines.

---

## Task 3: Backend — GenerateProductLabelsZpl: add store guard

**Files:**
- Modify: `src/backend/Application/Products/GenerateProductLabelsZpl/GenerateProductLabelsZplCommand.cs`

`ICurrentUser currentUser` is already injected. Add the guard after the missing-ID check (after line ~44 in current file), before the ShortCode guard.

- [ ] **Step 1: Add store guard after missing-ID check**

In `GenerateProductLabelsZplCommandHandler.Handle`, after this block:
```csharp
var missingId = request.ProductIds.FirstOrDefault(id => !productIdSet.Contains(id));
if (missingId != default)
{
    return Result.Failure<string>(ProductErrors.NotFound(missingId));
}
```

Add immediately after:
```csharp
        // StockOfficer may only generate labels for products belonging to their assigned store.
        if (currentUser.IsStockOfficer && products.Any(p => p.StoreId != currentUser.StoreId!.Value))
            return Result.Failure<string>(ProductErrors.StoreForbidden);
```

- [ ] **Step 2: Build to confirm no errors**

```powershell
cd src/backend/Api && dotnet build --no-restore -v q 2>&1 | Select-String -Pattern "error|warning" | Select-Object -First 20
```

Expected: zero `error` lines.

- [ ] **Step 3: Commit backend changes**

```powershell
git add src/backend/Application/Products/RestoreProduct/RestoreProductCommand.cs
git add src/backend/Application/Products/GenerateProductLabelsPdf/GenerateProductLabelsPdfCommand.cs
git add src/backend/Application/Products/GenerateProductLabelsZpl/GenerateProductLabelsZplCommand.cs
git commit -m "feat: enforce StockOfficer store ownership in Restore and GenerateLabels handlers"
```

---

## Task 4: Frontend — Add i18n key to all 3 translation files

**Files:**
- Modify: `src/angular/public/assets/i18n/tr-TR.json`
- Modify: `src/angular/public/assets/i18n/en-US.json`
- Modify: `src/angular/public/assets/i18n/de-DE.json`

Add the key `"labels.ownStoreOnly"` to each file in the `labels.*` section (near the existing `"labels.printLabels"` entry).

- [ ] **Step 1: Add key to tr-TR.json**

Find the line `"labels.printLabels": "Etiket Yazdır",` and add after it:
```json
  "labels.ownStoreOnly": "Seçili ürünler yalnızca kendi mağazanızdan olmalıdır",
```

- [ ] **Step 2: Add key to en-US.json**

Find the corresponding `"labels.printLabels"` entry and add after it:
```json
  "labels.ownStoreOnly": "Selected products must belong to your own store",
```

- [ ] **Step 3: Add key to de-DE.json**

Find the corresponding `"labels.printLabels"` entry and add after it:
```json
  "labels.ownStoreOnly": "Ausgewählte Produkte müssen aus Ihrem eigenen Geschäft stammen",
```

---

## Task 5: Frontend — Add `canPrintLabels` computed signal to product-list.ts

**Files:**
- Modify: `src/angular/src/app/features/products/product-list/product-list.ts`

Add `canPrintLabels` right after the `hasMixedStores` computed (currently lines 231–233). Both signals are about selection-level constraints, so they belong together.

- [ ] **Step 1: Add computed signal**

After this block:
```typescript
  readonly hasMixedStores = computed(
    () => new Set(this.selectedProducts().map((p) => p.storeId)).size > 1,
  );
```

Add:
```typescript
  // StockOfficer can only print labels for products from their own store.
  readonly canPrintLabels = computed(() => {
    if (!this.sessionStore.isStockOfficer()) return true;
    const storeId = this.sessionStore.storeId();
    return this.selectedProducts().every((p) => p.storeId === storeId);
  });
```

---

## Task 6: Frontend — Update both label buttons in product-list.html

**Files:**
- Modify: `src/angular/src/app/features/products/product-list/product-list.html`

There are two label buttons. Both need a wrapping `<span>` so PrimeNG's `pTooltip` is visible even when the button has `pointer-events: none` (disabled state).

- [ ] **Step 1: Update the header button (lines ~8–14)**

The tooltip must live on the `<span>` wrapper, not on the `<p-button>`, because a disabled button intercepts no pointer events.

Replace:
```html
        <p-button
          icon="pi pi-tag"
          [label]="t('labels.printLabels')"
          severity="secondary"
          [disabled]="selectedProducts().length === 0"
          (onClick)="showLabelDialog.set(true)"
        />
```

With:
```html
        <span
          class="inline-flex"
          [pTooltip]="!canPrintLabels() ? t('labels.ownStoreOnly') : ''"
          tooltipPosition="bottom"
        >
          <p-button
            icon="pi pi-tag"
            [label]="t('labels.printLabels')"
            severity="secondary"
            [disabled]="selectedProducts().length === 0 || !canPrintLabels()"
            (onClick)="showLabelDialog.set(true)"
          />
        </span>
```

- [ ] **Step 2: Update the selection bar button (lines ~355–364)**

Replace:
```html
          @if (sessionStore.canManageStore()) {
            <p-button
              icon="pi pi-tag"
              [label]="t('labels.printLabels')"
              severity="warn"
              size="small"
              [outlined]="true"
              (onClick)="showLabelDialog.set(true)"
            />
          }
```

With:
```html
          @if (sessionStore.canManageStore()) {
            <span
              class="inline-flex"
              [pTooltip]="!canPrintLabels() ? t('labels.ownStoreOnly') : ''"
              tooltipPosition="top"
            >
              <p-button
                icon="pi pi-tag"
                [label]="t('labels.printLabels')"
                severity="warn"
                size="small"
                [outlined]="true"
                [disabled]="!canPrintLabels()"
                (onClick)="showLabelDialog.set(true)"
              />
            </span>
          }
```

- [ ] **Step 3: Commit frontend changes**

```powershell
git add src/angular/public/assets/i18n/tr-TR.json
git add src/angular/public/assets/i18n/en-US.json
git add src/angular/public/assets/i18n/de-DE.json
git add src/angular/src/app/features/products/product-list/product-list.ts
git add src/angular/src/app/features/products/product-list/product-list.html
git commit -m "feat: disable label buttons for StockOfficer when products are from another store"
```

---

## Verification

**Backend:**
1. Log in as a StockOfficer user assigned to Store A.
2. Try to restore a product from Store B via `POST /api/Products/trash/{id}/restore` — expect `403 Forbidden` with code `Product.StoreScoped.Forbidden`.
3. Try `POST /api/Products/labels` or `POST /api/Products/labels/zpl` with product IDs from Store B — expect `403 Forbidden` with the same error code.
4. Repeat with products from Store A — expect `200 OK` / `204 No Content`.

**Frontend:**
1. Log in as a StockOfficer (Store A).
2. Select a product from Store B in the product list — the "Etiket Yazdır" button in the selection bar should become disabled and show the tooltip on hover.
3. Select only products from Store A — button is enabled, no tooltip.
4. In the header area, same behavior for the secondary-severity label button.
