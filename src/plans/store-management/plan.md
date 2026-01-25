# Store Management (Mağaza Yönetimi)

**Branch:** `feature/store-management`
**Description:** Implement full CRUD for store management with subscription limit enforcement
**Status:** ✅ COMPLETED (January 25, 2026)

## Goal

Enable tenants to create, edit, and delete stores within their subscription plan limits. Basic plan allows 1 store, Pro allows 3, Enterprise allows unlimited.

## Current State

### ✅ Already Implemented

- **Domain**: `Store` entity with Name, Description, Address, Phone, IsActive, TenantId
- **Backend**: `GetStoresQuery` returns list of stores
- **API**: `GET /stores` endpoint exists
- **Subscription Limits**: `ISubscriptionLimitService.CanAddStoreAsync()` already implemented
- **Frontend**: Stores loaded via `LookupDataService` for dropdowns

### ❌ Missing (To Implement)

- **Backend**: CreateStoreCommand, UpdateStoreCommand, DeleteStoreCommand, GetStoreByIdQuery, StoreErrors
- **API Endpoints**: POST, PUT, DELETE for stores
- **Frontend**: store-list component, store-form-dialog component, routing

## Implementation Steps

### Step 1: Backend - Domain Errors & DTOs

**Files:**

- `backend/Domain/Stores/StoreErrors.cs` (NEW)
- `backend/Application/Stores/Common/StoreSummaryDto.cs` (NEW - for list view)
- `backend/Application/Stores/Common/StoreDetailDto.cs` (NEW - for edit form)

**What:** Create domain error definitions and enhanced DTOs for store operations. StoreErrors will define NotFound, NameAlreadyExists, LimitReached errors. DTOs will include all fields needed for list and form views.

**Testing:** Build succeeds, no runtime errors

---

### Step 2: Backend - Create Store Command

**Files:**

- `backend/Application/Stores/CreateStore/CreateStoreCommand.cs` (NEW)
- `backend/Application/Stores/CreateStore/CreateStoreCommandValidator.cs` (NEW)

**What:** Implement CreateStoreCommand with:

- Subscription limit check via `ISubscriptionLimitService.CanAddStoreAsync()`
- Name validation (required, max 200 chars)
- Phone format validation (optional, max 50 chars)
- Return new store ID on success

**Testing:**

- Create store succeeds when under limit
- Create store fails with `Subscription.Limit.StoresReached` when at limit
- Validation errors for empty name

---

### Step 3: Backend - Update & Delete Store Commands

**Files:**

- `backend/Application/Stores/GetStoreById/GetStoreByIdQuery.cs` (NEW)
- `backend/Application/Stores/UpdateStore/UpdateStoreCommand.cs` (NEW)
- `backend/Application/Stores/UpdateStore/UpdateStoreCommandValidator.cs` (NEW)
- `backend/Application/Stores/DeleteStore/DeleteStoreCommand.cs` (NEW)

**What:** Implement remaining CRUD operations:

- GetStoreByIdQuery: Returns StoreDetailDto with all fields
- UpdateStoreCommand: Updates Name, Description, Address, Phone, IsActive
- DeleteStoreCommand: Soft delete (sets IsDeleted=true)

**Testing:**

- Update store changes values correctly
- Delete store sets IsDeleted flag
- Operations fail with NotFound for invalid IDs
- Operations fail for stores belonging to other tenants

---

### Step 4: Backend - API Endpoints

**Files:**

- `backend/Api/Endpoints/Stores.cs` (MODIFY)

**What:** Add new endpoints to existing Stores endpoint group:

- `POST /stores` → CreateStore (returns 201 Created with ID)
- `GET /stores/{id}` → GetStoreById (returns store detail)
- `PUT /stores/{id}` → UpdateStore (returns 204 No Content)
- `DELETE /stores/{id}` → DeleteStore (returns 204 No Content)

**Testing:**

- All endpoints return correct status codes
- Swagger shows all operations
- Run `npm run nswag` to regenerate client

---

### Step 5: Frontend - Store List Component

**Files:**

- `angular/src/app/features/stores/store.routes.ts` (NEW)
- `angular/src/app/features/stores/store-list/store-list.ts` (NEW)
- `angular/src/app/features/stores/store-list/store-list.html` (NEW)
- `angular/src/app/app.routes.ts` (MODIFY - add store routes)

**What:** Create store list page with:

- PrimeNG DataTable showing stores
- Columns: Name, Address, Phone, Active status, Actions
- Toolbar with "Create Store" button (disabled when at limit)
- Edit/Delete buttons per row
- Show subscription limit indicator (e.g., "1/3 stores used")

**Testing:**

- Navigate to `/dashboard/stores`
- List shows tenant's stores
- Create button respects subscription limit

---

### Step 6: Frontend - Store Form Dialog

**Files:**

- `angular/src/app/features/stores/store-form-dialog/store-form-dialog.ts` (NEW)
- `angular/src/app/features/stores/store-form-dialog/store-form-dialog.html` (NEW)
- `angular/src/app/features/stores/store-list/store-list.ts` (MODIFY)
- `angular/src/app/features/stores/store-list/store-list.html` (MODIFY)

**What:** Create store form dialog with:

- Fields: Name (required), Description (textarea), Address (textarea), Phone, IsActive (checkbox)
- Create mode: POST to create store
- Edit mode: Load store by ID, PUT to update
- Delete confirmation dialog
- Success/error toast messages (Turkish)
- Refresh LookupDataService after create/update/delete

**Testing:**

- Create new store → appears in list
- Edit store → changes saved
- Delete store → removed from list
- Form validations work
- Turkish messages displayed

---

## Subscription Limit Reference

| Plan       | MaxStores | Error Message                                                                      |
| ---------- | --------- | ---------------------------------------------------------------------------------- |
| Basic      | 1         | "Mağaza limiti aşıldı (1/1). Daha fazla mağaza eklemek için paketinizi yükseltin." |
| Pro        | 3         | "Mağaza limiti aşıldı (3/3). Daha fazla mağaza eklemek için paketinizi yükseltin." |
| Enterprise | ∞         | N/A                                                                                |

## Design Decisions

| Question               | Decision                                                                                 |
| ---------------------- | ---------------------------------------------------------------------------------------- |
| Delete with products?  | **Block** - "Bu mağazaya ait ürünler var, önce onları silin veya başka mağazaya taşıyın" |
| Store name uniqueness? | **Unique per tenant** - Same tenant cannot have two stores with same name                |
| Frontend location?     | **`/admin/stores`** - Under admin section                                                |

## Notes

- Store entity already has TenantId - multi-tenant isolation handled by existing query filters
- Products have FK to Store - cannot delete store with products (Restrict)
- LookupDataService needs refresh after store CRUD to update dropdowns across app
- Run `npm run nswag` in SEPARATE terminal after backend changes (backend must be running)
