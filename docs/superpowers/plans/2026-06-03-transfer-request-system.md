# Transfer Request System Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace instant bulk-move with an approval workflow: transfer requests are created, reviewed by the target store's TenantAdmin or StockOfficer, and products move only on approval — with real-time SSE notifications and a `/transfers` history page.

**Architecture:** Three new domain entities (`TransferRequest`, `TransferRequestItem`, `Notification`); CQRS handlers for create/approve/reject/list/detail; a singleton `INotificationService` with per-user `Channel<T>` for SSE push; `ProductMoveDialog` updated to submit requests; new lazy-table `/transfers` page in Angular.

**Tech Stack:** .NET 10 / C# 14, EF Core 10, MediatR, FluentValidation, Angular 21, PrimeNG 19, Tailwind v4, Transloco

**Key discoveries (do not re-derive):**
- `SecurityExtensions.TenantAdminOrStockOfficerPolicy` **already exists** — use it everywhere
- `SessionStore.isStockOfficer()` **already exists** — only add `canInitiateTransfer()`
- `ICurrentUser.IsStockOfficer` and `ICurrentUser.StoreId` **already exist**
- `IUserManager` lives at `src/backend/Application/Common/Interfaces/Authentication/IUserManager.cs`

---

## File Map

| File | Action |
|------|--------|
| `src/backend/Domain/Transfers/TransferRequest.cs` | Create |
| `src/backend/Domain/Transfers/TransferRequestItem.cs` | Create |
| `src/backend/Domain/Transfers/TransferRequestStatus.cs` | Create |
| `src/backend/Domain/Transfers/TransferRequestErrors.cs` | Create |
| `src/backend/Domain/Notifications/Notification.cs` | Create |
| `src/backend/Domain/Notifications/NotificationType.cs` | Create |
| `src/backend/Domain/Notifications/NotificationErrors.cs` | Create |
| `src/backend/Infrastructure/Data/Configurations/TransferRequestConfiguration.cs` | Create |
| `src/backend/Infrastructure/Data/Configurations/TransferRequestItemConfiguration.cs` | Create |
| `src/backend/Infrastructure/Data/Configurations/NotificationConfiguration.cs` | Create |
| `src/backend/Infrastructure/IApplicationDbContext.cs` | Modify — add 3 DbSets |
| `src/backend/Infrastructure/Data/Migrations/` | Create — EF migration |
| `src/backend/Application/Common/Interfaces/INotificationService.cs` | Create |
| `src/backend/Application/Common/Interfaces/Authentication/IUserManager.cs` | Modify — add store-scoped method |
| `src/backend/Infrastructure/Services/NotificationService.cs` | Create |
| `src/backend/Infrastructure/Authentication/UserManagerService.cs` | Modify — implement new method |
| `src/backend/Application/Common/CacheTags.cs` | Modify — add TransferRequests tag |
| `src/backend/Application/Transfers/Common/TransferRequestSummaryDto.cs` | Create |
| `src/backend/Application/Transfers/Common/TransferRequestDetailDto.cs` | Create |
| `src/backend/Application/Transfers/Create/CreateTransferRequestCommand.cs` | Create |
| `src/backend/Application/Transfers/Create/CreateTransferRequestCommandValidator.cs` | Create |
| `src/backend/Application/Transfers/Approve/ApproveTransferRequestCommand.cs` | Create |
| `src/backend/Application/Transfers/Approve/ApproveTransferRequestCommandValidator.cs` | Create |
| `src/backend/Application/Transfers/Reject/RejectTransferRequestCommand.cs` | Create |
| `src/backend/Application/Transfers/Reject/RejectTransferRequestCommandValidator.cs` | Create |
| `src/backend/Application/Transfers/GetList/GetTransferRequestsQuery.cs` | Create |
| `src/backend/Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs` | Create |
| `src/backend/Application/Notifications/Common/NotificationDto.cs` | Create |
| `src/backend/Application/Notifications/GetList/GetNotificationsQuery.cs` | Create |
| `src/backend/Application/Notifications/MarkRead/MarkNotificationsReadCommand.cs` | Create |
| `src/backend/Api/Endpoints/TransferRequests.cs` | Create |
| `src/backend/Api/Endpoints/Notifications.cs` | Create |
| `src/backend/Infrastructure/DependencyInjection.cs` | Modify — register singleton |
| `src/angular/src/app/core/api/api-client.ts` | Regenerate via NSwag |
| `src/angular/src/app/core/services/notification.service.ts` | Create |
| `src/angular/src/app/core/state/session-store.ts` | Modify — add canInitiateTransfer() |
| `src/angular/src/app/shared/components/notification-bell/notification-bell.ts` | Create |
| `src/angular/src/app/shared/components/notification-bell/notification-bell.html` | Create |
| `src/angular/src/app/core/layout/` (shell template) | Modify — add bell |
| `src/angular/src/app/features/transfers/transfer-list/transfer-list.ts` | Create |
| `src/angular/src/app/features/transfers/transfer-list/transfer-list.html` | Create |
| `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts` | Create |
| `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.html` | Create |
| `src/angular/src/app/features/transfers/routes.ts` | Create |
| `src/angular/src/app/app.routes.ts` | Modify — add transfers route |
| `src/angular/src/app/features/products/product-move-dialog/product-move-dialog.ts` | Modify |
| `src/angular/src/app/features/products/product-move-dialog/product-move-dialog.html` | Modify |
| `src/angular/src/app/features/products/product-list/product-list.ts` | Modify — role gate |
| 6 × i18n JSON files | Modify |

---

## Task 1: Domain Entities — Transfers

**Files:**
- Create: `src/backend/Domain/Transfers/TransferRequestStatus.cs`
- Create: `src/backend/Domain/Transfers/TransferRequest.cs`
- Create: `src/backend/Domain/Transfers/TransferRequestItem.cs`
- Create: `src/backend/Domain/Transfers/TransferRequestErrors.cs`

- [ ] **Create TransferRequestStatus enum**

```csharp
// src/backend/Domain/Transfers/TransferRequestStatus.cs
namespace KuyumSmart.Domain.Transfers;

public enum TransferRequestStatus
{
    Pending,
    Approved,
    Rejected,
}
```

- [ ] **Create TransferRequest entity**

```csharp
// src/backend/Domain/Transfers/TransferRequest.cs
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Transfers;

public class TransferRequest : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int SourceStoreId { get; set; }
    public int TargetStoreId { get; set; }
    public int RequestedByUserId { get; set; }
    public TransferRequestStatus Status { get; set; } = TransferRequestStatus.Pending;
    public string? Description { get; set; }
    public int? ReviewedByUserId { get; set; }
    public string? ReviewNote { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    public virtual ICollection<TransferRequestItem> Items { get; set; } = new List<TransferRequestItem>();
}
```

- [ ] **Create TransferRequestItem entity**

```csharp
// src/backend/Domain/Transfers/TransferRequestItem.cs
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Transfers;

public class TransferRequestItem : BaseEntity<int>
{
    public int TransferRequestId { get; set; }
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;

    public virtual TransferRequest TransferRequest { get; set; } = null!;
}
```

- [ ] **Create TransferRequestErrors**

```csharp
// src/backend/Domain/Transfers/TransferRequestErrors.cs
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Transfers;

public static class TransferRequestErrors
{
    public static readonly Error NotFound =
        Error.NotFound("TransferRequest.NotFound", "Transfer request not found.");

    public static readonly Error NotPending =
        Error.Problem("TransferRequest.NotPending", "Transfer request is no longer pending.");

    public static readonly Error SameStore =
        Error.Validation("TransferRequest.SameStore", "Target store must differ from source store.");

    public static readonly Error MixedSourceStores =
        Error.Validation("TransferRequest.MixedSourceStores", "All products must belong to the same source store.");

    public static readonly Error TargetStoreNotFound =
        Error.NotFound("TransferRequest.TargetStoreNotFound", "Target store not found.");

    public static readonly Error Forbidden =
        Error.Forbidden("TransferRequest.Forbidden", "You are not authorized to review this transfer request.");

    public static Error ProductsNotFound(int count) =>
        Error.NotFound("TransferRequest.ProductsNotFound", "One or more products were not found or are ineligible for transfer.");

    public static readonly Error NoProducts =
        Error.Validation("TransferRequest.NoProducts", "At least one product must be selected.");
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

Expected: no `error` lines.

- [ ] **Commit**

```bash
git add src/backend/Domain/Transfers/
git commit -m "feat: add TransferRequest domain entities"
```

---

## Task 2: Domain Entities — Notifications

**Files:**
- Create: `src/backend/Domain/Notifications/NotificationType.cs`
- Create: `src/backend/Domain/Notifications/Notification.cs`
- Create: `src/backend/Domain/Notifications/NotificationErrors.cs`

- [ ] **Create NotificationType enum**

```csharp
// src/backend/Domain/Notifications/NotificationType.cs
namespace KuyumSmart.Domain.Notifications;

public enum NotificationType
{
    TransferRequestCreated,
    TransferRequestApproved,
    TransferRequestRejected,
}
```

- [ ] **Create Notification entity**

```csharp
// src/backend/Domain/Notifications/Notification.cs
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Notifications;

public class Notification : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int UserId { get; set; }
    public NotificationType Type { get; set; }
    public string Payload { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
```

- [ ] **Create NotificationErrors**

```csharp
// src/backend/Domain/Notifications/NotificationErrors.cs
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Notifications;

public static class NotificationErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Notification.NotFound", "Notification not found.");
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Domain/Notifications/
git commit -m "feat: add Notification domain entity"
```

---

## Task 3: EF Configurations + IApplicationDbContext

**Files:**
- Create: `src/backend/Infrastructure/Data/Configurations/TransferRequestConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/TransferRequestItemConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/NotificationConfiguration.cs`
- Modify: `src/backend/Infrastructure/IApplicationDbContext.cs`

- [ ] **Read IApplicationDbContext to see existing DbSet pattern**

Read `src/backend/Infrastructure/IApplicationDbContext.cs` before editing.

- [ ] **Add DbSets to IApplicationDbContext**

Add these three lines inside the interface, following the existing pattern:

```csharp
DbSet<TransferRequest> TransferRequests { get; }
DbSet<TransferRequestItem> TransferRequestItems { get; }
DbSet<Notification> Notifications { get; }
```

Add the required using statements at the top:

```csharp
using KuyumSmart.Domain.Transfers;
using KuyumSmart.Domain.Notifications;
```

- [ ] **Create TransferRequestConfiguration**

```csharp
// src/backend/Infrastructure/Data/Configurations/TransferRequestConfiguration.cs
using KuyumSmart.Domain.Transfers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class TransferRequestConfiguration : IEntityTypeConfiguration<TransferRequest>
{
    public void Configure(EntityTypeBuilder<TransferRequest> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.ReviewNote).HasMaxLength(500);

        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.SourceStoreId });
        builder.HasIndex(x => new { x.TenantId, x.TargetStoreId });

        builder.HasMany(x => x.Items)
            .WithOne(x => x.TransferRequest)
            .HasForeignKey(x => x.TransferRequestId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
```

- [ ] **Create TransferRequestItemConfiguration**

```csharp
// src/backend/Infrastructure/Data/Configurations/TransferRequestItemConfiguration.cs
using KuyumSmart.Domain.Transfers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class TransferRequestItemConfiguration : IEntityTypeConfiguration<TransferRequestItem>
{
    public void Configure(EntityTypeBuilder<TransferRequestItem> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductCode).HasMaxLength(50).IsRequired();

        builder.HasIndex(x => x.TransferRequestId);
    }
}
```

- [ ] **Create NotificationConfiguration**

```csharp
// src/backend/Infrastructure/Data/Configurations/NotificationConfiguration.cs
using KuyumSmart.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Payload).HasMaxLength(2000).IsRequired();

        builder.HasIndex(x => new { x.UserId, x.IsRead });
        builder.HasIndex(x => new { x.TenantId, x.UserId });
    }
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Infrastructure/Data/Configurations/ src/backend/Infrastructure/IApplicationDbContext.cs
git commit -m "feat: add EF configurations for TransferRequest and Notification"
```

---

## Task 4: Database Migration

- [ ] **Add migration** (run from repo root `src/`)

```powershell
dotnet ef migrations add AddTransferRequestsAndNotifications `
  --project src/backend/Infrastructure `
  --startup-project src/backend/Api `
  --output-dir Data/Migrations
```

- [ ] **Review the generated migration file** to confirm three tables: `TransferRequests`, `TransferRequestItems`, `Notifications` with correct columns and indexes.

- [ ] **Apply migration**

```powershell
dotnet ef database update `
  --project src/backend/Infrastructure `
  --startup-project src/backend/Api
```

Expected: "Done."

- [ ] **Commit**

```bash
git add src/backend/Infrastructure/Data/Migrations/
git commit -m "feat: migration AddTransferRequestsAndNotifications"
```

---

## Task 5: INotificationService + Implementation

**Files:**
- Create: `src/backend/Application/Common/Interfaces/INotificationService.cs`
- Create: `src/backend/Infrastructure/Services/NotificationService.cs`

- [ ] **Create INotificationService interface**

```csharp
// src/backend/Application/Common/Interfaces/INotificationService.cs
using System.Threading.Channels;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Common.Interfaces;

public record NotificationSseEvent(int NotificationId, NotificationType Type, string Payload);

public interface INotificationService
{
    ChannelReader<NotificationSseEvent> Subscribe(int userId);
    void Unsubscribe(int userId);
    void Push(int userId, NotificationSseEvent evt);
}
```

- [ ] **Create NotificationService implementation**

```csharp
// src/backend/Infrastructure/Services/NotificationService.cs
using System.Collections.Concurrent;
using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces;

namespace KuyumSmart.Infrastructure.Services;

public sealed class NotificationService : INotificationService
{
    private readonly ConcurrentDictionary<int, Channel<NotificationSseEvent>> _channels = new();

    public ChannelReader<NotificationSseEvent> Subscribe(int userId)
    {
        var channel = Channel.CreateUnbounded<NotificationSseEvent>(
            new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
        _channels[userId] = channel;
        return channel.Reader;
    }

    public void Unsubscribe(int userId)
    {
        if (_channels.TryRemove(userId, out var channel))
            channel.Writer.TryComplete();
    }

    public void Push(int userId, NotificationSseEvent evt)
    {
        if (_channels.TryGetValue(userId, out var channel))
            channel.Writer.TryWrite(evt);
    }
}
```

- [ ] **Register as singleton in Infrastructure DI**

Read `src/backend/Infrastructure/DependencyInjection.cs`, then add near the `IQrScanEventBus` registration:

```csharp
services.AddSingleton<INotificationService, NotificationService>();
```

Add using: `using KuyumSmart.Infrastructure.Services;`

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Common/Interfaces/INotificationService.cs \
        src/backend/Infrastructure/Services/NotificationService.cs \
        src/backend/Infrastructure/DependencyInjection.cs
git commit -m "feat: add INotificationService with per-user SSE channel"
```

---

## Task 6: IUserManager — Store-Scoped Role Query

**Files:**
- Modify: `src/backend/Application/Common/Interfaces/Authentication/IUserManager.cs`
- Modify: `src/backend/Infrastructure/Authentication/UserManagerService.cs`

- [ ] **Read both files before editing**

Read `src/backend/Application/Common/Interfaces/Authentication/IUserManager.cs` and `src/backend/Infrastructure/Authentication/UserManagerService.cs` to understand existing patterns.

- [ ] **Add method to IUserManager interface**

Add to the interface (follow existing method style):

```csharp
/// <summary>Returns user IDs that have <paramref name="roleName"/> and whose StoreId claim equals <paramref name="storeId"/>.</summary>
Task<List<int>> GetUserIdsByRoleAndStoreAsync(string roleName, int storeId, CancellationToken ct = default);
```

- [ ] **Implement in UserManagerService**

Find the StoreId claim type constant used in the existing code (look for `ClaimTypes.StoreId` or a custom constant like `AppClaimTypes.StoreId` — it will be in the same file or `ClaimsIdentityExtensions.cs`). Then add:

```csharp
public async Task<List<int>> GetUserIdsByRoleAndStoreAsync(string roleName, int storeId, CancellationToken ct = default)
{
    // Find the role ID
    var role = await _roleManager.FindByNameAsync(roleName);
    if (role is null) return [];

    // Get user IDs for that role with matching StoreId claim
    // Replace "StoreId" with the actual claim type constant used in this project
    return await _dbContext.UserRoles
        .Where(ur => ur.RoleId == role.Id)
        .Join(_dbContext.UserClaims.Where(uc => uc.ClaimType == "StoreId" && uc.ClaimValue == storeId.ToString()),
            ur => ur.UserId,
            uc => uc.UserId,
            (ur, _) => ur.UserId)
        .ToListAsync(ct);
}
```

> **Note:** Check the actual claim type string used in `ClaimsPrincipalFactory.cs` or wherever StoreId is written to claims. Replace `"StoreId"` with the correct constant.

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Common/Interfaces/Authentication/IUserManager.cs \
        src/backend/Infrastructure/Authentication/UserManagerService.cs
git commit -m "feat: add GetUserIdsByRoleAndStoreAsync to IUserManager"
```

---

## Task 7: CacheTags + Transfer DTOs

**Files:**
- Modify: `src/backend/Application/Common/CacheTags.cs`
- Create: `src/backend/Application/Transfers/Common/TransferRequestSummaryDto.cs`
- Create: `src/backend/Application/Transfers/Common/TransferRequestDetailDto.cs`

- [ ] **Add tag to CacheTags.cs**

Open `src/backend/Application/Common/CacheTags.cs` and add:

```csharp
public const string TransferRequests = "transfer-requests";
```

- [ ] **Create TransferRequestSummaryDto**

```csharp
// src/backend/Application/Transfers/Common/TransferRequestSummaryDto.cs
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestSummaryDto(
    int Id,
    TransferRequestStatus Status,
    int SourceStoreId,
    string SourceStoreName,
    int TargetStoreId,
    string TargetStoreName,
    int ProductCount,
    string? Description,
    string RequestedByFullName,
    DateTimeOffset Created,
    DateTimeOffset? ReviewedAt,
    string? ReviewedByFullName,
    string? ReviewNote
);
```

- [ ] **Create TransferRequestDetailDto**

```csharp
// src/backend/Application/Transfers/Common/TransferRequestDetailDto.cs
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Common;

public record TransferRequestItemDto(int ProductId, string ProductCode, string? ProductName);

public record TransferRequestDetailDto(
    int Id,
    TransferRequestStatus Status,
    int SourceStoreId,
    string SourceStoreName,
    int TargetStoreId,
    string TargetStoreName,
    string? Description,
    string RequestedByFullName,
    DateTimeOffset Created,
    DateTimeOffset? ReviewedAt,
    string? ReviewedByFullName,
    string? ReviewNote,
    IReadOnlyList<TransferRequestItemDto> Items
);
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Common/CacheTags.cs src/backend/Application/Transfers/
git commit -m "feat: add TransferRequest DTOs and cache tag"
```

---

## Task 8: CreateTransferRequestCommand

**Files:**
- Create: `src/backend/Application/Transfers/Create/CreateTransferRequestCommand.cs`
- Create: `src/backend/Application/Transfers/Create/CreateTransferRequestCommandValidator.cs`

- [ ] **Create command + handler**

```csharp
// src/backend/Application/Transfers/Create/CreateTransferRequestCommand.cs
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Create;

public sealed record CreateTransferRequestCommand(
    int TargetStoreId,
    IReadOnlyList<int> ProductIds,
    string? Description
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TransferRequests];
}

public class CreateTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IUserManager userManager,
    INotificationService notificationService
) : ICommandHandler<CreateTransferRequestCommand, int>
{
    public async Task<Result<int>> Handle(CreateTransferRequestCommand request, CancellationToken ct)
    {
        // Verify target store exists within tenant (global tenant filter applies)
        var targetStore = await dbContext.Stores
            .FirstOrDefaultAsync(s => s.Id == request.TargetStoreId, ct);
        if (targetStore is null)
            return Result.Failure<int>(TransferRequestErrors.TargetStoreNotFound);

        // Load products
        var products = await dbContext.Products
            .Where(p => request.ProductIds.Contains(p.Id) && p.State != ProductState.Deleted)
            .ToListAsync(ct);

        if (products.Count != request.ProductIds.Count)
            return Result.Failure<int>(TransferRequestErrors.ProductsNotFound(request.ProductIds.Count - products.Count));

        // Determine source store
        int sourceStoreId;
        if (currentUser.IsStockOfficer)
        {
            sourceStoreId = currentUser.StoreId!.Value;
            // Ensure all products belong to the officer's store
            if (products.Any(p => p.StoreId != sourceStoreId))
                return Result.Failure<int>(TransferRequestErrors.MixedSourceStores);
        }
        else
        {
            // TenantAdmin: all products must share the same source store
            var storeIds = products.Select(p => p.StoreId).Distinct().ToList();
            if (storeIds.Count > 1)
                return Result.Failure<int>(TransferRequestErrors.MixedSourceStores);
            sourceStoreId = storeIds[0];
        }

        if (sourceStoreId == request.TargetStoreId)
            return Result.Failure<int>(TransferRequestErrors.SameStore);

        // Create transfer request
        var transferRequest = new TransferRequest
        {
            TenantId = currentUser.TenantId!.Value,
            SourceStoreId = sourceStoreId,
            TargetStoreId = request.TargetStoreId,
            RequestedByUserId = currentUser.UserId!.Value,
            Status = TransferRequestStatus.Pending,
            Description = request.Description,
            Items = products.Select(p => new TransferRequestItem
            {
                ProductId = p.Id,
                ProductCode = p.Code,
            }).ToList(),
        };

        dbContext.TransferRequests.Add(transferRequest);

        // Determine recipients: all TenantAdmins + StockOfficers of target store
        var tenantAdminIds = await userManager.GetUserIdsByRoleAsync(Roles.TenantAdmin, ct);
        var stockOfficerIds = await userManager.GetUserIdsByRoleAndStoreAsync(Roles.StockOfficer, request.TargetStoreId, ct);
        var recipientIds = tenantAdminIds.Union(stockOfficerIds).Distinct().ToList();

        // Persist notifications
        var notifications = recipientIds.Select(userId => new Notification
        {
            TenantId = currentUser.TenantId!.Value,
            UserId = userId,
            Type = NotificationType.TransferRequestCreated,
            Payload = $"{{\"transferRequestId\":0,\"sourceStore\":\"{sourceStoreId}\",\"targetStore\":\"{request.TargetStoreId}\",\"productCount\":{products.Count}}}",
        }).ToList();

        dbContext.Notifications.AddRange(notifications);
        await dbContext.SaveChangesAsync(ct);

        // Update payload with real transfer request ID, then push SSE
        foreach (var (notification, i) in notifications.Select((n, i) => (n, i)))
        {
            var payload = $"{{\"transferRequestId\":{transferRequest.Id},\"sourceStoreId\":{sourceStoreId},\"targetStoreId\":{request.TargetStoreId},\"productCount\":{products.Count}}}";
            notification.Payload = payload;
            notificationService.Push(notification.UserId, new NotificationSseEvent(notification.Id, NotificationType.TransferRequestCreated, payload));
        }

        await dbContext.SaveChangesAsync(ct);

        return Result.Success(transferRequest.Id);
    }
}
```

> **Note on `GetUserIdsByRoleAsync`:** Check if the existing `IUserManager.GetUserIdsByRoleAsync` accepts a `CancellationToken`. If not, remove the `ct` parameter from those calls.

- [ ] **Create validator**

```csharp
// src/backend/Application/Transfers/Create/CreateTransferRequestCommandValidator.cs
using FluentValidation;

namespace KuyumSmart.Application.Transfers.Create;

public class CreateTransferRequestCommandValidator : AbstractValidator<CreateTransferRequestCommand>
{
    public CreateTransferRequestCommandValidator()
    {
        RuleFor(x => x.TargetStoreId).GreaterThan(0);
        RuleFor(x => x.ProductIds).NotEmpty()
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("Duplicate product IDs.")
            .Must(ids => ids.Count <= 100).WithMessage("Maximum 100 products per transfer request.");
        RuleForEach(x => x.ProductIds).GreaterThan(0);
        RuleFor(x => x.Description).MaximumLength(500).When(x => x.Description is not null);
    }
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Transfers/Create/
git commit -m "feat: add CreateTransferRequestCommand"
```

---

## Task 9: ApproveTransferRequestCommand

**Files:**
- Create: `src/backend/Application/Transfers/Approve/ApproveTransferRequestCommand.cs`
- Create: `src/backend/Application/Transfers/Approve/ApproveTransferRequestCommandValidator.cs`

- [ ] **Create command + handler**

```csharp
// src/backend/Application/Transfers/Approve/ApproveTransferRequestCommand.cs
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Approve;

public sealed record ApproveTransferRequestCommand(int TransferRequestId, string? ReviewNote)
    : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.TransferRequests, CacheTags.TenantReport];
}

public class ApproveTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    INotificationService notificationService
) : ICommandHandler<ApproveTransferRequestCommand>
{
    public async Task<Result> Handle(ApproveTransferRequestCommand request, CancellationToken ct)
    {
        var transferRequest = await dbContext.TransferRequests
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == request.TransferRequestId, ct);

        if (transferRequest is null)
            return Result.Failure(TransferRequestErrors.NotFound);

        if (transferRequest.Status != TransferRequestStatus.Pending)
            return Result.Failure(TransferRequestErrors.NotPending);

        // StockOfficer may only approve transfers targeting their own store
        if (currentUser.IsStockOfficer && currentUser.StoreId != transferRequest.TargetStoreId)
            return Result.Failure(TransferRequestErrors.Forbidden);

        // Move products
        var productIds = transferRequest.Items.Select(i => i.ProductId).ToList();
        var products = await dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(ct);

        foreach (var product in products)
            product.StoreId = transferRequest.TargetStoreId;

        // Update request
        transferRequest.Status = TransferRequestStatus.Approved;
        transferRequest.ReviewedByUserId = currentUser.UserId!.Value;
        transferRequest.ReviewedAt = DateTimeOffset.UtcNow;
        transferRequest.ReviewNote = request.ReviewNote;

        // Notify requester
        var payload = $"{{\"transferRequestId\":{transferRequest.Id},\"targetStoreId\":{transferRequest.TargetStoreId},\"productCount\":{products.Count}}}";
        var notification = new Notification
        {
            TenantId = currentUser.TenantId!.Value,
            UserId = transferRequest.RequestedByUserId,
            Type = NotificationType.TransferRequestApproved,
            Payload = payload,
        };
        dbContext.Notifications.Add(notification);

        await dbContext.SaveChangesAsync(ct);

        notificationService.Push(transferRequest.RequestedByUserId,
            new NotificationSseEvent(notification.Id, NotificationType.TransferRequestApproved, payload));

        return Result.Success();
    }
}
```

- [ ] **Create validator**

```csharp
// src/backend/Application/Transfers/Approve/ApproveTransferRequestCommandValidator.cs
using FluentValidation;

namespace KuyumSmart.Application.Transfers.Approve;

public class ApproveTransferRequestCommandValidator : AbstractValidator<ApproveTransferRequestCommand>
{
    public ApproveTransferRequestCommandValidator()
    {
        RuleFor(x => x.TransferRequestId).GreaterThan(0);
        RuleFor(x => x.ReviewNote).MaximumLength(500).When(x => x.ReviewNote is not null);
    }
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Transfers/Approve/
git commit -m "feat: add ApproveTransferRequestCommand"
```

---

## Task 10: RejectTransferRequestCommand

**Files:**
- Create: `src/backend/Application/Transfers/Reject/RejectTransferRequestCommand.cs`
- Create: `src/backend/Application/Transfers/Reject/RejectTransferRequestCommandValidator.cs`

- [ ] **Create command + handler**

```csharp
// src/backend/Application/Transfers/Reject/RejectTransferRequestCommand.cs
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Reject;

public sealed record RejectTransferRequestCommand(int TransferRequestId, string? ReviewNote)
    : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TransferRequests];
}

public class RejectTransferRequestCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    INotificationService notificationService
) : ICommandHandler<RejectTransferRequestCommand>
{
    public async Task<Result> Handle(RejectTransferRequestCommand request, CancellationToken ct)
    {
        var transferRequest = await dbContext.TransferRequests
            .FirstOrDefaultAsync(x => x.Id == request.TransferRequestId, ct);

        if (transferRequest is null)
            return Result.Failure(TransferRequestErrors.NotFound);

        if (transferRequest.Status != TransferRequestStatus.Pending)
            return Result.Failure(TransferRequestErrors.NotPending);

        if (currentUser.IsStockOfficer && currentUser.StoreId != transferRequest.TargetStoreId)
            return Result.Failure(TransferRequestErrors.Forbidden);

        transferRequest.Status = TransferRequestStatus.Rejected;
        transferRequest.ReviewedByUserId = currentUser.UserId!.Value;
        transferRequest.ReviewedAt = DateTimeOffset.UtcNow;
        transferRequest.ReviewNote = request.ReviewNote;

        var payload = $"{{\"transferRequestId\":{transferRequest.Id},\"targetStoreId\":{transferRequest.TargetStoreId}}}";
        var notification = new Notification
        {
            TenantId = currentUser.TenantId!.Value,
            UserId = transferRequest.RequestedByUserId,
            Type = NotificationType.TransferRequestRejected,
            Payload = payload,
        };
        dbContext.Notifications.Add(notification);

        await dbContext.SaveChangesAsync(ct);

        notificationService.Push(transferRequest.RequestedByUserId,
            new NotificationSseEvent(notification.Id, NotificationType.TransferRequestRejected, payload));

        return Result.Success();
    }
}
```

- [ ] **Create validator**

```csharp
// src/backend/Application/Transfers/Reject/RejectTransferRequestCommandValidator.cs
using FluentValidation;

namespace KuyumSmart.Application.Transfers.Reject;

public class RejectTransferRequestCommandValidator : AbstractValidator<RejectTransferRequestCommand>
{
    public RejectTransferRequestCommandValidator()
    {
        RuleFor(x => x.TransferRequestId).GreaterThan(0);
        RuleFor(x => x.ReviewNote).MaximumLength(500).When(x => x.ReviewNote is not null);
    }
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Transfers/Reject/
git commit -m "feat: add RejectTransferRequestCommand"
```

---

## Task 11: GetTransferRequestsQuery + GetTransferRequestDetailQuery

**Files:**
- Create: `src/backend/Application/Transfers/GetList/GetTransferRequestsQuery.cs`
- Create: `src/backend/Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs`

- [ ] **Create GetTransferRequestsQuery**

```csharp
// src/backend/Application/Transfers/GetList/GetTransferRequestsQuery.cs
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.GetList;

public sealed record GetTransferRequestsQuery(
    TransferRequestStatus? Status,
    int? SourceStoreId,
    int? TargetStoreId,
    DateTimeOffset? CreatedAfter,
    DateTimeOffset? CreatedBefore,
    int PageNumber,
    int PageSize,
    string? OrderBy
) : IQuery<PagedList<TransferRequestSummaryDto>>, ITenantScoped, ICacheableQuery
{
    public string CacheKey => $"transfer-requests:{Status}:{SourceStoreId}:{TargetStoreId}:{CreatedAfter}:{CreatedBefore}:{PageNumber}:{PageSize}:{OrderBy}";
    public TimeSpan? Expiration => TimeSpan.FromMinutes(5);
    public IReadOnlyCollection<string> Tags => [CacheTags.TransferRequests];
}

public class GetTransferRequestsQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser
) : IQueryHandler<GetTransferRequestsQuery, PagedList<TransferRequestSummaryDto>>
{
    public async Task<Result<PagedList<TransferRequestSummaryDto>>> Handle(
        GetTransferRequestsQuery request, CancellationToken ct)
    {
        var query = dbContext.TransferRequests
            .Include(x => x.Items)
            .AsQueryable();

        // StockOfficer only sees requests for their store
        if (currentUser.IsStockOfficer)
        {
            var storeId = currentUser.StoreId!.Value;
            query = query.Where(x => x.SourceStoreId == storeId || x.TargetStoreId == storeId);
        }

        query = query
            .WhereIf(request.Status, x => x.Status == request.Status!.Value)
            .WhereIf(request.SourceStoreId, x => x.SourceStoreId == request.SourceStoreId!.Value)
            .WhereIf(request.TargetStoreId, x => x.TargetStoreId == request.TargetStoreId!.Value)
            .WhereIf(request.CreatedAfter.HasValue, x => x.Created >= request.CreatedAfter!.Value)
            .WhereIf(request.CreatedBefore.HasValue, x => x.Created <= request.CreatedBefore!.Value);

        var result = await query
            .OrderBy(request.OrderBy ?? "Created desc")
            .ProjectToPagedAsync<TransferRequestSummaryDto>(request);

        return Result.Success(result);
    }
}
```

> **Mapster projection note:** `ProjectToPagedAsync<TransferRequestSummaryDto>` requires Mapster config for `TransferRequest → TransferRequestSummaryDto`. Add a mapping registration in `Application/Common/Mappings/` following the existing pattern in the project. The mapping must resolve `SourceStoreName`, `TargetStoreName`, `RequestedByFullName`, `ReviewedByFullName`, and `ProductCount` from navigation properties or separate joins. If the project uses inline `Select()` instead of Mapster for complex projections, switch to `Select(x => new TransferRequestSummaryDto(...))` and call `.PageByAsync(request)` instead.

- [ ] **Create GetTransferRequestDetailQuery**

```csharp
// src/backend/Application/Transfers/GetDetail/GetTransferRequestDetailQuery.cs
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Application.Transfers.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.GetDetail;

public sealed record GetTransferRequestDetailQuery(int TransferRequestId)
    : IQuery<TransferRequestDetailDto>, ITenantScoped;

public class GetTransferRequestDetailQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser
) : IQueryHandler<GetTransferRequestDetailQuery, TransferRequestDetailDto>
{
    public async Task<Result<TransferRequestDetailDto>> Handle(
        GetTransferRequestDetailQuery request, CancellationToken ct)
    {
        var tr = await dbContext.TransferRequests
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == request.TransferRequestId, ct);

        if (tr is null)
            return Result.Failure<TransferRequestDetailDto>(TransferRequestErrors.NotFound);

        if (currentUser.IsStockOfficer)
        {
            var storeId = currentUser.StoreId!.Value;
            if (tr.SourceStoreId != storeId && tr.TargetStoreId != storeId)
                return Result.Failure<TransferRequestDetailDto>(TransferRequestErrors.Forbidden);
        }

        // Resolve store names and user names
        var sourceStore = await dbContext.Stores.FindAsync([tr.SourceStoreId], ct);
        var targetStore = await dbContext.Stores.FindAsync([tr.TargetStoreId], ct);

        var items = tr.Items.Select(i => new TransferRequestItemDto(
            i.ProductId, i.ProductCode,
            dbContext.Products.Local.FirstOrDefault(p => p.Id == i.ProductId)?.ProductName
        )).ToList();

        var dto = new TransferRequestDetailDto(
            tr.Id, tr.Status,
            tr.SourceStoreId, sourceStore?.Name ?? "-",
            tr.TargetStoreId, targetStore?.Name ?? "-",
            tr.Description,
            tr.RequestedByUserId.ToString(), // replace with user name lookup if available
            tr.Created,
            tr.ReviewedAt,
            tr.ReviewedByUserId?.ToString(),
            tr.ReviewNote,
            items
        );

        return Result.Success(dto);
    }
}
```

> **User name resolution:** Look at how other detail queries in the project resolve user names (e.g. `ProductDto.CreatedByFullName`). Follow the same approach — typically a join against `AspNetUsers` or a separate lookup. Update the handler accordingly.

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Transfers/GetList/ src/backend/Application/Transfers/GetDetail/
git commit -m "feat: add GetTransferRequests queries"
```

---

## Task 12: Notification CQRS

**Files:**
- Create: `src/backend/Application/Notifications/Common/NotificationDto.cs`
- Create: `src/backend/Application/Notifications/GetList/GetNotificationsQuery.cs`
- Create: `src/backend/Application/Notifications/MarkRead/MarkNotificationsReadCommand.cs`

- [ ] **Create NotificationDto**

```csharp
// src/backend/Application/Notifications/Common/NotificationDto.cs
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

public record NotificationDto(
    int Id,
    NotificationType Type,
    string Payload,
    bool IsRead,
    DateTimeOffset Created
);
```

- [ ] **Create GetNotificationsQuery**

```csharp
// src/backend/Application/Notifications/GetList/GetNotificationsQuery.cs
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Application.Notifications.GetList;

public sealed record GetNotificationsQuery : IQuery<List<NotificationDto>>;

public class GetNotificationsQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser
) : IQueryHandler<GetNotificationsQuery, List<NotificationDto>>
{
    public async Task<Result<List<NotificationDto>>> Handle(
        GetNotificationsQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        var items = await dbContext.Notifications
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.Created)
            .Take(50)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Payload, n.IsRead, n.Created))
            .ToListAsync(ct);

        return Result.Success(items);
    }
}
```

- [ ] **Create MarkNotificationsReadCommand**

```csharp
// src/backend/Application/Notifications/MarkRead/MarkNotificationsReadCommand.cs
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Messaging;
using KuyumSmart.Domain.Common;

namespace KuyumSmart.Application.Notifications.MarkRead;

public sealed record MarkNotificationsReadCommand : ICommand;

public class MarkNotificationsReadCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser
) : ICommandHandler<MarkNotificationsReadCommand>
{
    public async Task<Result> Handle(MarkNotificationsReadCommand request, CancellationToken ct)
    {
        var userId = currentUser.UserId!.Value;
        var now = DateTimeOffset.UtcNow;

        await dbContext.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, now), ct);

        return Result.Success();
    }
}
```

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Application/Notifications/
git commit -m "feat: add Notification CQRS (GetList, MarkRead)"
```

---

## Task 13: API Endpoints

**Files:**
- Create: `src/backend/Api/Endpoints/TransferRequests.cs`
- Create: `src/backend/Api/Endpoints/Notifications.cs`

- [ ] **Read existing Products.cs endpoint to confirm pattern**

Read `src/backend/Api/Endpoints/Products.cs` (first ~30 lines) to confirm class structure and using statements.

- [ ] **Create TransferRequests endpoint**

> NSwag generates Angular client method names from the C# static method names (camelCased). Use descriptive names so the generated client reads clearly: `CreateTransferRequest` → `createTransferRequest()`, `GetTransferRequests` → `getTransferRequests()`, etc.

```csharp
// src/backend/Api/Endpoints/TransferRequests.cs
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Transfers.Approve;
using KuyumSmart.Application.Transfers.Create;
using KuyumSmart.Application.Transfers.GetDetail;
using KuyumSmart.Application.Transfers.GetList;
using KuyumSmart.Application.Transfers.Reject;
using KuyumSmart.Domain.Transfers;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Endpoints;

public class TransferRequests : EndpointGroupBase
{
    public override string GroupName => "transfer-requests";

    public override void Map(RouteGroupBuilder group)
    {
        group.MapPost(CreateTransferRequest)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrStockOfficerPolicy);

        group.MapPost(ApproveTransferRequest, "{id}/approve")
            .RequireAuthorization(SecurityExtensions.TenantAdminOrStockOfficerPolicy);

        group.MapPost(RejectTransferRequest, "{id}/reject")
            .RequireAuthorization(SecurityExtensions.TenantAdminOrStockOfficerPolicy);

        group.MapGet(GetTransferRequests)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrStockOfficerPolicy);

        group.MapGet(GetTransferRequestDetail, "{id}")
            .RequireAuthorization(SecurityExtensions.TenantAdminOrStockOfficerPolicy);
    }

    static async Task<IResult> CreateTransferRequest(CreateTransferRequestCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    static async Task<IResult> ApproveTransferRequest(int id, [FromBody] ReviewTransferRequestBody body, IMediator mediator)
    {
        var result = await mediator.Send(new ApproveTransferRequestCommand(id, body.ReviewNote));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    static async Task<IResult> RejectTransferRequest(int id, [FromBody] ReviewTransferRequestBody body, IMediator mediator)
    {
        var result = await mediator.Send(new RejectTransferRequestCommand(id, body.ReviewNote));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    static async Task<IResult> GetTransferRequests(
        [AsParameters] GetTransferRequestsQuery query, IMediator mediator)
    {
        var result = await mediator.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    static async Task<IResult> GetTransferRequestDetail(int id, IMediator mediator)
    {
        var result = await mediator.Send(new GetTransferRequestDetailQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

public record ReviewTransferRequestBody(string? ReviewNote);
```

- [ ] **Create Notifications endpoint**

> NSwag generates: `GetNotifications` → `getNotifications()`, `MarkNotificationsRead` → `markNotificationsRead()`.

```csharp
// src/backend/Api/Endpoints/Notifications.cs
using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Notifications.GetList;
using KuyumSmart.Application.Notifications.MarkRead;
using MediatR;

namespace KuyumSmart.Api.Endpoints;

public class Notifications : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder group)
    {
        group.MapGet(GetNotifications).RequireAuthorization();
        group.MapPost(MarkNotificationsRead, "read-all").RequireAuthorization();
        group.MapGet(StreamNotifications, "stream").RequireAuthorization();
    }

    static async Task<IResult> GetNotifications(IMediator mediator)
    {
        var result = await mediator.Send(new GetNotificationsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    static async Task<IResult> MarkNotificationsRead(IMediator mediator)
    {
        var result = await mediator.Send(new MarkNotificationsReadCommand());
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    static async Task StreamNotifications(
        ICurrentUser currentUser,
        INotificationService notificationService,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId) return;

        httpContext.Response.ContentType = "text/event-stream";
        httpContext.Response.Headers["Cache-Control"] = "no-cache";
        httpContext.Response.Headers["X-Accel-Buffering"] = "no";

        var reader = notificationService.Subscribe(userId);
        try
        {
            await foreach (var evt in reader.ReadAllAsync(ct))
            {
                var json = JsonSerializer.Serialize(evt, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                await httpContext.Response.WriteAsync($"data: {json}\n\n", ct);
                await httpContext.Response.Body.FlushAsync(ct);
            }
        }
        finally
        {
            notificationService.Unsubscribe(userId);
        }
    }
}
```

> **Important:** The `Stream` endpoint returns `Task` (not `Task<IResult>`) because it writes directly to the response. Ensure `MapGet(Stream, "stream")` compiles — if the project requires `IResult` return type, wrap in `Results.Ok()` before the streaming starts. Check the QR scan SSE endpoint in `src/backend/Api/Endpoints/` for the exact pattern used.

- [ ] **Verify compile**

```powershell
cd src/backend && dotnet build --no-restore 2>&1 | Select-String "error"
```

- [ ] **Commit**

```bash
git add src/backend/Api/Endpoints/TransferRequests.cs src/backend/Api/Endpoints/Notifications.cs
git commit -m "feat: add TransferRequests and Notifications API endpoints"
```

---

## Task 14: Backend i18n (3 files)

**Files:**
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.tr.json`
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.en.json`
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.de.json`

- [ ] **Read each file to find insertion point**, then add these keys following existing structure.

**AppTranslations.tr.json** — add:
```json
"Error.TransferRequest.NotFound": "Transfer talebi bulunamadı.",
"Error.TransferRequest.NotPending": "Transfer talebi artık beklemede değil.",
"Error.TransferRequest.SameStore": "Hedef mağaza kaynak mağazadan farklı olmalıdır.",
"Error.TransferRequest.MixedSourceStores": "Tüm ürünler aynı kaynak mağazaya ait olmalıdır.",
"Error.TransferRequest.TargetStoreNotFound": "Hedef mağaza bulunamadı.",
"Error.TransferRequest.Forbidden": "Bu transfer talebini inceleme yetkiniz yok.",
"Error.TransferRequest.ProductsNotFound": "Bir veya daha fazla ürün bulunamadı veya transfer için uygun değil.",
"Error.TransferRequest.NoProducts": "En az bir ürün seçilmelidir."
```

**AppTranslations.en.json** — add:
```json
"Error.TransferRequest.NotFound": "Transfer request not found.",
"Error.TransferRequest.NotPending": "Transfer request is no longer pending.",
"Error.TransferRequest.SameStore": "Target store must differ from the source store.",
"Error.TransferRequest.MixedSourceStores": "All products must belong to the same source store.",
"Error.TransferRequest.TargetStoreNotFound": "Target store not found.",
"Error.TransferRequest.Forbidden": "You are not authorized to review this transfer request.",
"Error.TransferRequest.ProductsNotFound": "One or more products were not found or are ineligible for transfer.",
"Error.TransferRequest.NoProducts": "At least one product must be selected."
```

**AppTranslations.de.json** — add:
```json
"Error.TransferRequest.NotFound": "Transferanfrage nicht gefunden.",
"Error.TransferRequest.NotPending": "Transferanfrage ist nicht mehr ausstehend.",
"Error.TransferRequest.SameStore": "Das Ziellager muss sich vom Quelllager unterscheiden.",
"Error.TransferRequest.MixedSourceStores": "Alle Produkte müssen zum selben Quelllager gehören.",
"Error.TransferRequest.TargetStoreNotFound": "Ziellager nicht gefunden.",
"Error.TransferRequest.Forbidden": "Sie sind nicht berechtigt, diese Transferanfrage zu überprüfen.",
"Error.TransferRequest.ProductsNotFound": "Ein oder mehrere Produkte wurden nicht gefunden oder sind nicht für den Transfer geeignet.",
"Error.TransferRequest.NoProducts": "Es muss mindestens ein Produkt ausgewählt werden."
```

- [ ] **Verify compile + dotnet run**

```powershell
cd src/backend/Api && dotnet run
```

Open `https://localhost:5122/swagger` and confirm `TransferRequests` and `Notifications` endpoint groups appear.

- [ ] **Commit**

```bash
git add src/backend/Api/Resources/Localization/
git commit -m "feat: add backend i18n keys for TransferRequest errors"
```

---

## Task 15: NSwag Regeneration

- [ ] **Terminal 1 — start backend**

```powershell
cd src/backend/Api && dotnet run
```

- [ ] **Terminal 2 — regenerate client**

```powershell
cd src/angular && npm run nswag
```

Wait for "Done" before proceeding.

- [ ] **Verify new types in api-client.ts**

```powershell
Select-String "TransferRequest\|Notification" src/angular/src/app/core/api/api-client.ts | Select-Object -First 20
```

Expected: `TransferRequestSummaryDto`, `NotificationDto`, `TransferRequestsClient`, `NotificationsClient` are present.

- [ ] **Commit**

```bash
git add src/angular/src/app/core/api/api-client.ts
git commit -m "chore: regenerate NSwag client with TransferRequest and Notification endpoints"
```

---

## Task 16: Angular NotificationService

**Files:**
- Create: `src/angular/src/app/core/services/notification.service.ts`
- Modify: `src/angular/src/app/core/state/session-store.ts`

- [ ] **Read session-store.ts to confirm isStockOfficer() exists and find insertion point for canInitiateTransfer**

- [ ] **Add canInitiateTransfer to SessionStore**

Find the `isStockOfficer` computed signal and add below it:

```typescript
readonly canInitiateTransfer = computed(() => this.isTenantAdmin() || this.isStockOfficer());
```

- [ ] **Create NotificationService**

```typescript
// src/angular/src/app/core/services/notification.service.ts
import { computed, effect, inject, Injectable, signal } from '@angular/core';
import { NotificationDto, NotificationsClient } from '@core/api/api-client';
import { SessionStore } from '@core/state';

interface NotificationSseEvent {
  notificationId: number;
  type: string;
  payload: string;
}

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly notificationsClient = inject(NotificationsClient);
  private readonly sessionStore = inject(SessionStore);

  readonly notifications = signal<NotificationDto[]>([]);
  readonly unreadCount = computed(() => this.notifications().filter((n) => !n.isRead).length);

  private eventSource: EventSource | null = null;
  private reconnectTimer: ReturnType<typeof setTimeout> | null = null;
  private reconnectDelay = 5000;

  constructor() {
    effect(() => {
      if (this.sessionStore.isAuthenticated()) {
        this.loadNotifications();
        this.connect();
      } else {
        this.disconnect();
        this.notifications.set([]);
      }
    });
  }

  private loadNotifications(): void {
    // NSwag generates getNotifications() from the C# method name GetNotifications
    this.notificationsClient.getNotifications().subscribe({
      next: (items) => this.notifications.set(items),
      error: () => {},
    });
  }

  private connect(): void {
    if (this.eventSource) return;

    this.eventSource = new EventSource('/api/notifications/stream', { withCredentials: true });

    this.eventSource.onmessage = (event) => {
      try {
        const data: NotificationSseEvent = JSON.parse(event.data);
        const newNotification: NotificationDto = {
          id: data.notificationId,
          type: data.type as any,
          payload: data.payload,
          isRead: false,
          created: new Date().toISOString() as any,
        };
        this.notifications.update((prev) => [newNotification, ...prev]);
        this.reconnectDelay = 5000;
      } catch {}
    };

    this.eventSource.onerror = () => {
      this.eventSource?.close();
      this.eventSource = null;
      this.scheduleReconnect();
    };
  }

  private scheduleReconnect(): void {
    if (this.reconnectTimer) clearTimeout(this.reconnectTimer);
    this.reconnectTimer = setTimeout(() => {
      if (this.sessionStore.isAuthenticated()) {
        this.connect();
      }
      this.reconnectDelay = Math.min(this.reconnectDelay * 2, 30000);
    }, this.reconnectDelay);
  }

  private disconnect(): void {
    this.eventSource?.close();
    this.eventSource = null;
    if (this.reconnectTimer) {
      clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
  }

  markAllRead(): void {
    // NSwag generates markNotificationsRead() from C# method name MarkNotificationsRead
    this.notificationsClient.markNotificationsRead().subscribe({
      next: () => {
        this.notifications.update((prev) =>
          prev.map((n) => ({ ...n, isRead: true }))
        );
      },
      error: () => {},
    });
  }
}
```

> **Note on `isAuthenticated`:** Check if `SessionStore` exposes `isAuthenticated`. If not, use `computed(() => this.sessionStore.userId() !== null)` or whatever signal indicates login state.

- [ ] **Verify compile**

```powershell
cd src/angular && npm run build -- --configuration development 2>&1 | Select-String "ERROR"
```

Expected: no `ERROR` lines.

- [ ] **Commit**

```bash
git add src/angular/src/app/core/services/notification.service.ts \
        src/angular/src/app/core/state/session-store.ts
git commit -m "feat: add Angular NotificationService with SSE and SessionStore.canInitiateTransfer"
```

---

## Task 17: NotificationBell Component

**Files:**
- Create: `src/angular/src/app/shared/components/notification-bell/notification-bell.ts`
- Create: `src/angular/src/app/shared/components/notification-bell/notification-bell.html`

- [ ] **Read the app shell template to understand navbar structure**

Read `src/angular/src/app/core/layout/` — list files, then read the main shell/topbar template.

- [ ] **Create notification-bell.ts**

```typescript
// src/angular/src/app/shared/components/notification-bell/notification-bell.ts
import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { NotificationService } from '@core/services/notification.service';
import { BadgeModule } from 'primeng/badge';
import { ButtonModule } from 'primeng/button';
import { OverlayPanelModule } from 'primeng/overlaypanel';
import { TagModule } from 'primeng/tag';

@Component({
  selector: 'app-notification-bell',
  imports: [ButtonModule, BadgeModule, OverlayPanelModule, TagModule, RouterLink],
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  readonly notificationService = inject(NotificationService);
  protected readonly t = injectT();
}
```

- [ ] **Create notification-bell.html**

```html
<!-- src/angular/src/app/shared/components/notification-bell/notification-bell.html -->
<div class="relative">
  <p-button
    icon="pi pi-bell"
    [rounded]="true"
    severity="secondary"
    [text]="true"
    (click)="op.toggle($event)"
    [badge]="notificationService.unreadCount() > 0 ? notificationService.unreadCount().toString() : ''"
    badgeSeverity="danger"
  />

  <p-overlayPanel #op styleClass="w-80">
    <div class="flex items-center justify-between mb-3">
      <span class="font-semibold text-sm">{{ t('notification.title') }}</span>
      @if (notificationService.unreadCount() > 0) {
        <p-button
          [label]="t('notification.markAllRead')"
          size="small"
          [text]="true"
          (click)="notificationService.markAllRead(); op.hide()"
        />
      }
    </div>

    @if (notificationService.notifications().length === 0) {
      <p class="text-sm text-surface-500 text-center py-4">{{ t('notification.empty') }}</p>
    } @else {
      <div class="flex flex-col gap-2 max-h-80 overflow-y-auto">
        @for (n of notificationService.notifications().slice(0, 10); track n.id) {
          <a
            routerLink="/transfers"
            (click)="op.hide()"
            class="flex items-start gap-2 p-2 rounded hover:bg-surface-100 cursor-pointer no-underline"
            [class.opacity-60]="n.isRead"
          >
            <i class="pi pi-arrow-right-arrow-left text-primary mt-0.5"></i>
            <div class="flex flex-col gap-0.5 flex-1 min-w-0">
              <span class="text-xs font-medium text-surface-700 truncate">
                {{ t('notification.' + n.type) }}
              </span>
              <span class="text-xs text-surface-500">{{ n.created | date: 'dd.MM.yyyy HH:mm' }}</span>
            </div>
            @if (!n.isRead) {
              <span class="w-2 h-2 rounded-full bg-primary flex-shrink-0 mt-1"></span>
            }
          </a>
        }
      </div>
    }
  </p-overlayPanel>
</div>
```

- [ ] **Add NotificationBell to shell/topbar**

In the shell topbar template, find the user profile button area and add `<app-notification-bell />` before it. Import `NotificationBell` in the shell component's `imports` array.

- [ ] **Verify compile**

```powershell
cd src/angular && npm run build -- --configuration development 2>&1 | Select-String "ERROR"
```

- [ ] **Commit**

```bash
git add src/angular/src/app/shared/components/notification-bell/ \
        src/angular/src/app/core/layout/
git commit -m "feat: add NotificationBell component to shell topbar"
```

---

## Task 18: Transfer List Page

**Files:**
- Create: `src/angular/src/app/features/transfers/transfer-list/transfer-list.ts`
- Create: `src/angular/src/app/features/transfers/transfer-list/transfer-list.html`
- Create: `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts`
- Create: `src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.html`
- Create: `src/angular/src/app/features/transfers/routes.ts`

- [ ] **Create transfer-detail-dialog.ts**

```typescript
// src/angular/src/app/features/transfers/transfer-detail-dialog/transfer-detail-dialog.ts
import { DatePipe } from '@angular/common';
import { Component, inject, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TransferRequestDetailDto, TransferRequestStatus, TransferRequestsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputTextareaModule } from 'primeng/inputtextarea';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';

@Component({
  selector: 'app-transfer-detail-dialog',
  imports: [DialogModule, ButtonModule, TableModule, TagModule, DatePipe, InputTextareaModule, FormsModule],
  templateUrl: './transfer-detail-dialog.html',
})
export class TransferDetailDialog {
  private readonly client = inject(TransferRequestsClient);
  private readonly toast = inject(ToastHelper);
  readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  readonly visible = model<boolean>(false);
  readonly detail = input<TransferRequestDetailDto | null>(null);
  readonly reviewed = output<void>();

  readonly reviewNote = signal<string>('');
  readonly inProgress = signal(false);

  readonly TransferRequestStatus = TransferRequestStatus;

  canReview(): boolean {
    const d = this.detail();
    if (!d || d.status !== TransferRequestStatus.Pending) return false;
    if (this.sessionStore.isTenantAdmin()) return true;
    if (this.sessionStore.isStockOfficer()) {
      return d.targetStoreId === this.sessionStore.storeId();
    }
    return false;
  }

  approve(): void {
    const d = this.detail();
    if (!d) return;
    this.inProgress.set(true);
    this.client.approve(d.id, { reviewNote: this.reviewNote() || null }).subscribe({
      next: () => {
        this.toast.success(this.t('transferRequest.approveSuccess'));
        this.visible.set(false);
        this.reviewed.emit();
      },
      error: () => this.inProgress.set(false),
      complete: () => this.inProgress.set(false),
    });
  }

  reject(): void {
    const d = this.detail();
    if (!d) return;
    this.inProgress.set(true);
    this.client.reject(d.id, { reviewNote: this.reviewNote() || null }).subscribe({
      next: () => {
        this.toast.success(this.t('transferRequest.rejectSuccess'));
        this.visible.set(false);
        this.reviewed.emit();
      },
      error: () => this.inProgress.set(false),
      complete: () => this.inProgress.set(false),
    });
  }
}
```

- [ ] **Create transfer-detail-dialog.html**

```html
<!-- transfer-detail-dialog.html -->
<p-dialog
  [(visible)]="visible"
  [header]="t('transferRequest.detailTitle')"
  [modal]="true"
  styleClass="w-full max-w-2xl"
  [draggable]="false"
>
  @if (detail(); as d) {
    <div class="flex flex-col gap-4">
      <div class="grid grid-cols-2 gap-3 text-sm">
        <div><span class="text-surface-500">{{ t('transferRequest.sourceStore') }}:</span> {{ d.sourceStoreName }}</div>
        <div><span class="text-surface-500">{{ t('transferRequest.targetStore') }}:</span> {{ d.targetStoreName }}</div>
        <div><span class="text-surface-500">{{ t('transferRequest.requestedBy') }}:</span> {{ d.requestedByFullName }}</div>
        <div><span class="text-surface-500">{{ t('transferRequest.createdAt') }}:</span> {{ d.created | date:'dd.MM.yyyy HH:mm' }}</div>
        @if (d.description) {
          <div class="col-span-2"><span class="text-surface-500">{{ t('transferRequest.description') }}:</span> {{ d.description }}</div>
        }
        @if (d.reviewNote) {
          <div class="col-span-2"><span class="text-surface-500">{{ t('transferRequest.reviewNote') }}:</span> {{ d.reviewNote }}</div>
        }
      </div>

      <p-table [value]="d.items" size="small">
        <ng-template pTemplate="header">
          <tr>
            <th>{{ t('transferRequest.productCode') }}</th>
            <th>{{ t('transferRequest.productName') }}</th>
          </tr>
        </ng-template>
        <ng-template pTemplate="body" let-item>
          <tr>
            <td>{{ item.productCode }}</td>
            <td>{{ item.productName ?? '-' }}</td>
          </tr>
        </ng-template>
      </p-table>

      @if (canReview()) {
        <div class="flex flex-col gap-2">
          <label class="text-sm font-medium">{{ t('transferRequest.reviewNote') }}</label>
          <textarea
            pInputTextarea
            [rows]="3"
            [ngModel]="reviewNote()"
            (ngModelChange)="reviewNote.set($event)"
            [placeholder]="t('transferRequest.reviewNotePlaceholder')"
            [maxlength]="500"
          ></textarea>
        </div>
        <div class="flex gap-2 justify-end">
          <p-button
            [label]="t('transferRequest.reject')"
            severity="danger"
            [outlined]="true"
            [disabled]="inProgress()"
            (click)="reject()"
          />
          <p-button
            [label]="t('transferRequest.approve')"
            severity="success"
            [loading]="inProgress()"
            (click)="approve()"
          />
        </div>
      }
    </div>
  }
</p-dialog>
```

- [ ] **Create transfer-list.ts**

```typescript
// src/angular/src/app/features/transfers/transfer-list/transfer-list.ts
import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import {
  TransferRequestDetailDto,
  TransferRequestsClient,
  TransferRequestStatus,
  TransferRequestSummaryDto,
} from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { DateRangeBinding } from '@core/utils/date-range-binding';
import { LookupData } from '@core/data/lookup-data';
import { FilterPanel, PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DatePickerModule } from 'primeng/datepicker';
import { SelectModule } from 'primeng/select';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToolbarModule } from 'primeng/toolbar';
import { TransferDetailDialog } from '../transfer-detail-dialog/transfer-detail-dialog';

@Component({
  selector: 'app-transfer-list',
  imports: [
    ReactiveFormsModule, DatePipe, TableModule, ButtonModule, TagModule,
    SelectModule, DatePickerModule, SkeletonModule, ToolbarModule,
    FilterPanel, PageHeader, TableStateDirective, TransferDetailDialog,
  ],
  providers: [TableState],
  templateUrl: './transfer-list.html',
})
export class TransferList {
  private readonly fb = inject(FormBuilder);
  private readonly client = inject(TransferRequestsClient);
  readonly sessionStore = inject(SessionStore);
  readonly lookupService = inject(LookupData);
  readonly table = inject(TableState<TransferRequestSummaryDto>);
  protected readonly t = injectT();

  readonly filterForm = this.fb.group({
    status: [null as TransferRequestStatus | null],
    sourceStoreId: [null as number | null],
    targetStoreId: [null as number | null],
    createdAtRange: [null as Date[] | null],
  });

  readonly createdAtRange = new DateRangeBinding(this.filterForm.controls.createdAtRange);

  readonly statusOptions = [
    { label: this.t('transferRequest.status.pending'), value: TransferRequestStatus.Pending },
    { label: this.t('transferRequest.status.approved'), value: TransferRequestStatus.Approved },
    { label: this.t('transferRequest.status.rejected'), value: TransferRequestStatus.Rejected },
  ];

  readonly selectedDetail = signal<TransferRequestDetailDto | null>(null);
  readonly detailVisible = signal(false);

  protected readonly skeletonItems = Array.from({ length: 10 });

  constructor() {
    this.table.withFilter(this.filterForm).connectSource((f, args) => {
      const cr = DateRangeBinding.formatPair(f.createdAtRange);
      return this.client.getTransferRequests(
        f.status ?? undefined,
        f.sourceStoreId ?? undefined,
        f.targetStoreId ?? undefined,
        cr?.after,
        cr?.before,
        ...args
      );
    });
  }

  openDetail(id: number): void {
    this.client.getTransferRequestDetail(id).subscribe({
      next: (dto) => {
        this.selectedDetail.set(dto);
        this.detailVisible.set(true);
      },
    });
  }

  onReviewed(): void {
    this.table.reload();
  }

  getStatusSeverity(status: TransferRequestStatus): string {
    switch (status) {
      case TransferRequestStatus.Pending: return 'warn';
      case TransferRequestStatus.Approved: return 'success';
      case TransferRequestStatus.Rejected: return 'danger';
    }
  }
}
```

- [ ] **Create transfer-list.html**

```html
<!-- transfer-list.html -->
<app-page-header [title]="t('transferRequest.title')" />

<app-filter-panel [form]="filterForm">
  <div class="grid grid-cols-2 md:grid-cols-4 gap-3">
    <p-select
      [options]="statusOptions"
      [formControl]="filterForm.controls.status"
      [placeholder]="t('transferRequest.statusFilter')"
      [showClear]="true"
      optionLabel="label"
      optionValue="value"
    />
    <p-select
      [options]="lookupService.stores()"
      [formControl]="filterForm.controls.sourceStoreId"
      [placeholder]="t('transferRequest.sourceStore')"
      [showClear]="true"
      optionLabel="name"
      optionValue="id"
    />
    <p-select
      [options]="lookupService.stores()"
      [formControl]="filterForm.controls.targetStoreId"
      [placeholder]="t('transferRequest.targetStore')"
      [showClear]="true"
      optionLabel="name"
      optionValue="id"
    />
    <p-datepicker
      [formControl]="filterForm.controls.createdAtRange"
      selectionMode="range"
      [placeholder]="t('common.dateRange')"
      [showClear]="true"
    />
  </div>
</app-filter-panel>

<p-table
  [appTableState]="table"
  [lazy]="true"
  [paginator]="true"
  dataKey="id"
  styleClass="p-datatable-sm"
>
  <ng-template pTemplate="header">
    <tr>
      <th pSortableColumn="Created">{{ t('transferRequest.createdAt') }}<p-sortIcon field="Created" /></th>
      <th>{{ t('transferRequest.sourceStore') }}</th>
      <th>{{ t('transferRequest.targetStore') }}</th>
      <th>{{ t('transferRequest.productCount') }}</th>
      <th>{{ t('transferRequest.status.label') }}</th>
      <th>{{ t('common.actions') }}</th>
    </tr>
  </ng-template>

  <ng-template pTemplate="body" let-row>
    <tr>
      <td>{{ row.created | date:'dd.MM.yyyy HH:mm' }}</td>
      <td>{{ row.sourceStoreName }}</td>
      <td>{{ row.targetStoreName }}</td>
      <td>{{ row.productCount }}</td>
      <td>
        <p-tag [severity]="getStatusSeverity(row.status)" [value]="t('transferRequest.status.' + row.status.toLowerCase())" />
      </td>
      <td>
        <p-button icon="pi pi-eye" [rounded]="true" [text]="true" size="small" (click)="openDetail(row.id)" />
      </td>
    </tr>
  </ng-template>

  <ng-template pTemplate="loadingbody">
    @for (item of skeletonItems; track $index) {
      <tr><td colspan="6"><p-skeleton /></td></tr>
    }
  </ng-template>

  <ng-template pTemplate="emptymessage">
    <tr><td colspan="6" class="text-center py-8 text-surface-500">{{ t('transferRequest.empty') }}</td></tr>
  </ng-template>
</p-table>

<app-transfer-detail-dialog
  [(visible)]="detailVisible"
  [detail]="selectedDetail()"
  (reviewed)="onReviewed()"
/>
```

- [ ] **Create routes.ts**

```typescript
// src/angular/src/app/features/transfers/routes.ts
import { Routes } from '@angular/router';
import { transferRoleGuard } from '@core/guards/transfer-role.guard'; // create this guard
import { TransferList } from './transfer-list/transfer-list';

export const TRANSFER_ROUTES: Routes = [
  { path: '', component: TransferList, canActivate: [transferRoleGuard] },
];
```

Create the guard at `src/angular/src/app/core/guards/transfer-role.guard.ts`:

```typescript
// src/angular/src/app/core/guards/transfer-role.guard.ts
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { SessionStore } from '@core/state';

export const transferRoleGuard = () => {
  const session = inject(SessionStore);
  const router = inject(Router);
  if (session.canInitiateTransfer()) return true;
  return router.createUrlTree(['/']);
};
```

- [ ] **Verify compile**

```powershell
cd src/angular && npm run build -- --configuration development 2>&1 | Select-String "ERROR"
```

- [ ] **Commit**

```bash
git add src/angular/src/app/features/transfers/ src/angular/src/app/core/guards/transfer-role.guard.ts
git commit -m "feat: add TransferList page and TransferDetailDialog"
```

---

## Task 19: Routes + Nav Menu

**Files:**
- Modify: `src/angular/src/app/app.routes.ts`
- Modify: nav menu file (find via `src/angular/src/app/core/layout/`)

- [ ] **Read app.routes.ts and nav menu file**

- [ ] **Add transfers route to app.routes.ts**

Inside the protected/authenticated route group (where other feature routes live), add:

```typescript
{
  path: 'transfers',
  loadChildren: () =>
    import('./features/transfers/routes').then((m) => m.TRANSFER_ROUTES),
},
```

- [ ] **Add nav menu item**

In the menu items file (where Stores, Products, etc. are defined), add a transfers item visible only to TenantAdmin + StockOfficer. Follow the exact pattern of existing role-gated items:

```typescript
{
  label: t('transferRequest.navLabel'),
  icon: 'pi pi-arrow-right-arrow-left',
  routerLink: '/transfers',
  visible: sessionStore.canInitiateTransfer(),
},
```

- [ ] **Verify compile**

```powershell
cd src/angular && npm run build -- --configuration development 2>&1 | Select-String "ERROR"
```

- [ ] **Commit**

```bash
git add src/angular/src/app/app.routes.ts src/angular/src/app/core/layout/
git commit -m "feat: register /transfers route and nav menu item"
```

---

## Task 20: Update ProductMoveDialog

**Files:**
- Modify: `src/angular/src/app/features/products/product-move-dialog/product-move-dialog.ts`
- Modify: `src/angular/src/app/features/products/product-move-dialog/product-move-dialog.html`
- Modify: `src/angular/src/app/features/products/product-list/product-list.ts`
- Modify: `src/angular/src/app/features/products/product-list/product-list.html`

- [ ] **Read both move-dialog files and product-list.html before editing**

- [ ] **Update product-move-dialog.ts**

Replace the `bulkMoveProductsToStore` call with `createTransferRequest`. Key changes:

1. Inject `TransferRequestsClient` instead of (or in addition to) `ProductsClient`
2. Add `description = signal<string>('')`
3. Compute `filteredStores` to exclude current store: if all selected products share the same `storeId`, filter that id out. If mixed (should not happen per backend validation), show all.
4. On submit call `client.createTransferRequest({ targetStoreId, productIds, description })` 
5. Success message: `t('transferRequest.createSuccess')`

```typescript
// Key changes inside product-move-dialog.ts:

// Add import
import { TransferRequestsClient } from '@core/api/api-client';

// Inject
private readonly transferClient = inject(TransferRequestsClient);

// New signal
readonly description = signal<string>('');

// Filtered stores: exclude source store
readonly availableStores = computed(() => {
  const products = this.products();
  const sourceStoreId = products.length > 0 ? products[0].storeId : null;
  const stores = this.lookupService.stores();
  return sourceStoreId != null ? stores.filter(s => s.id !== sourceStoreId) : stores;
});

// submit() — replace old implementation
submit(): void {
  const targetStoreId = this.targetStoreId();
  if (!targetStoreId) return;
  this.inProgress.set(true);
  const productIds = this.products().map(p => p.id);
  this.transferClient.createTransferRequest({
    targetStoreId,
    productIds,
    description: this.description() || null,
  }).subscribe({
    next: () => {
      this.toast.success(this.t('transferRequest.createSuccess', { count: productIds.length }));
      this.visible.set(false);
      this.moved.emit();
      this.description.set('');
    },
    error: () => this.inProgress.set(false),
    complete: () => this.inProgress.set(false),
  });
}
```

- [ ] **Update product-move-dialog.html**

1. Replace store dropdown binding from `lookupService.stores()` to `availableStores()`
2. Add a description textarea above the footer buttons:

```html
<div class="flex flex-col gap-1 mt-3">
  <label class="text-sm">{{ t('transferRequest.descriptionLabel') }}</label>
  <textarea
    pInputTextarea
    [rows]="3"
    [ngModel]="description()"
    (ngModelChange)="description.set($event)"
    [placeholder]="t('transferRequest.descriptionPlaceholder')"
    [maxlength]="500"
  ></textarea>
</div>
```

3. Update dialog header key from `productList.moveToStoreHeader` to `transferRequest.createTitle`

- [ ] **Update product-list.ts/html — role gate the Move button**

In `product-list.html`, find the Move button and wrap or add `*ngIf` / `@if`:

```html
@if (sessionStore.canInitiateTransfer()) {
  <!-- existing move button / selected actions toolbar -->
}
```

Follow the pattern of other role-gated buttons in the same template.

- [ ] **Verify compile**

```powershell
cd src/angular && npm run build -- --configuration development 2>&1 | Select-String "ERROR"
```

- [ ] **Commit**

```bash
git add src/angular/src/app/features/products/product-move-dialog/ \
        src/angular/src/app/features/products/product-list/
git commit -m "feat: ProductMoveDialog creates transfer requests instead of instant move; role-gate Move button"
```

---

## Task 21: Frontend i18n (3 files)

**Files:**
- Modify: `src/angular/public/assets/i18n/tr-TR.json`
- Modify: `src/angular/public/assets/i18n/en-US.json`
- Modify: `src/angular/public/assets/i18n/de-DE.json`

- [ ] **Add to tr-TR.json**

```json
"transferRequest": {
  "title": "Transfer Talepleri",
  "navLabel": "Transferler",
  "createTitle": "Transfer Talebi Oluştur",
  "detailTitle": "Transfer Talebi Detayı",
  "descriptionLabel": "Açıklama",
  "descriptionPlaceholder": "Transfer hakkında açıklama ekleyin (isteğe bağlı)",
  "sourceStore": "Kaynak Mağaza",
  "targetStore": "Hedef Mağaza",
  "productCount": "Ürün Sayısı",
  "productCode": "Ürün Kodu",
  "productName": "Ürün Adı",
  "requestedBy": "Talep Eden",
  "createdAt": "Tarih",
  "reviewNote": "İnceleme Notu",
  "reviewNotePlaceholder": "İnceleme notu ekleyin (isteğe bağlı)",
  "statusFilter": "Durum filtresi",
  "empty": "Transfer talebi bulunamadı.",
  "createSuccess": "Transfer talebi oluşturuldu. Onay bekleniyor.",
  "approveSuccess": "Transfer talebi onaylandı.",
  "rejectSuccess": "Transfer talebi reddedildi.",
  "approve": "Onayla",
  "reject": "Reddet",
  "status": {
    "label": "Durum",
    "pending": "Beklemede",
    "approved": "Onaylandı",
    "rejected": "Reddedildi"
  }
},
"notification": {
  "title": "Bildirimler",
  "markAllRead": "Tümünü okundu işaretle",
  "empty": "Bildirim yok.",
  "TransferRequestCreated": "Yeni transfer talebi oluşturuldu",
  "TransferRequestApproved": "Transfer talebi onaylandı",
  "TransferRequestRejected": "Transfer talebi reddedildi"
}
```

- [ ] **Add to en-US.json**

```json
"transferRequest": {
  "title": "Transfer Requests",
  "navLabel": "Transfers",
  "createTitle": "Create Transfer Request",
  "detailTitle": "Transfer Request Detail",
  "descriptionLabel": "Description",
  "descriptionPlaceholder": "Add a description for the transfer (optional)",
  "sourceStore": "Source Store",
  "targetStore": "Target Store",
  "productCount": "Products",
  "productCode": "Product Code",
  "productName": "Product Name",
  "requestedBy": "Requested By",
  "createdAt": "Date",
  "reviewNote": "Review Note",
  "reviewNotePlaceholder": "Add a review note (optional)",
  "statusFilter": "Status filter",
  "empty": "No transfer requests found.",
  "createSuccess": "Transfer request created. Awaiting approval.",
  "approveSuccess": "Transfer request approved.",
  "rejectSuccess": "Transfer request rejected.",
  "approve": "Approve",
  "reject": "Reject",
  "status": {
    "label": "Status",
    "pending": "Pending",
    "approved": "Approved",
    "rejected": "Rejected"
  }
},
"notification": {
  "title": "Notifications",
  "markAllRead": "Mark all as read",
  "empty": "No notifications.",
  "TransferRequestCreated": "New transfer request created",
  "TransferRequestApproved": "Transfer request approved",
  "TransferRequestRejected": "Transfer request rejected"
}
```

- [ ] **Add to de-DE.json**

```json
"transferRequest": {
  "title": "Transferanfragen",
  "navLabel": "Transfers",
  "createTitle": "Transferanfrage erstellen",
  "detailTitle": "Transferanfrage Detail",
  "descriptionLabel": "Beschreibung",
  "descriptionPlaceholder": "Beschreibung hinzufügen (optional)",
  "sourceStore": "Quelllager",
  "targetStore": "Ziellager",
  "productCount": "Produkte",
  "productCode": "Produktcode",
  "productName": "Produktname",
  "requestedBy": "Angefordert von",
  "createdAt": "Datum",
  "reviewNote": "Prüfnotiz",
  "reviewNotePlaceholder": "Prüfnotiz hinzufügen (optional)",
  "statusFilter": "Status filtern",
  "empty": "Keine Transferanfragen gefunden.",
  "createSuccess": "Transferanfrage erstellt. Warte auf Genehmigung.",
  "approveSuccess": "Transferanfrage genehmigt.",
  "rejectSuccess": "Transferanfrage abgelehnt.",
  "approve": "Genehmigen",
  "reject": "Ablehnen",
  "status": {
    "label": "Status",
    "pending": "Ausstehend",
    "approved": "Genehmigt",
    "rejected": "Abgelehnt"
  }
},
"notification": {
  "title": "Benachrichtigungen",
  "markAllRead": "Alle als gelesen markieren",
  "empty": "Keine Benachrichtigungen.",
  "TransferRequestCreated": "Neue Transferanfrage erstellt",
  "TransferRequestApproved": "Transferanfrage genehmigt",
  "TransferRequestRejected": "Transferanfrage abgelehnt"
}
```

- [ ] **Final compile check**

```powershell
cd src/angular && npm run build -- --configuration development 2>&1 | Select-String "ERROR"
```

```powershell
cd src/backend && dotnet build 2>&1 | Select-String "error"
```

Both must pass with zero errors.

- [ ] **Commit**

```bash
git add src/angular/public/assets/i18n/
git commit -m "feat: add frontend i18n keys for transfers and notifications"
```

---

## Verification Checklist

- [ ] Login as `StoreStaff` → Move button not visible on Products page
- [ ] Login as `StockOfficer` (Store A) → Move button visible; open dialog → Store A not in target dropdown; add description and submit → request created with Pending status
- [ ] Login as `TenantAdmin` → navigate to `/transfers` → pending request visible
- [ ] `TenantAdmin` opens detail → Approve with note → products appear in target store; requester bell shows approved notification
- [ ] Create another request → `TenantAdmin` rejects → requester bell shows rejected notification
- [ ] `StockOfficer` of Store B cannot approve a request targeting Store A
- [ ] Go offline (disconnect EventSource) → create a request → reconnect → bell badge shows unread notification
- [ ] Filter `/transfers` by status, source store, date range → correct results
- [ ] `ng build --configuration production` and `dotnet build` both succeed with zero errors
