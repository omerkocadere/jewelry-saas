# Order tracking: quick-add a production stage, delete any stage — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every tenant role adds a production stage from the two stage pickers by typing its name, and the owner deletes any stage, one or many, while the pieces on it keep its name.

**Architecture:** `ProductionStage.IsActive` goes; `TrackedOrderLine` gains `RetiredStageName`, written by one tenant-filtered bulk update when stages are deleted and cleared by the next `SetStage`. A new add-only command sits on the every-role route group; rename, recolour, delete and the delete's piece counts stay on the owner's. On the client one shared `app-stage-picker` (a `p-select` whose first row adds the typed name) serves the list's bottom bar and the order drawer; the settings tab gains checkboxes and one confirmation with the counts.

**Tech Stack:** .NET 10 / C# 14, EF Core (SQL Server), MediatR, FluentValidation, xUnit; Angular 22 (standalone, zoneless, signals), PrimeNG 22, Tailwind v4, Orval, Vitest.

**Spec:** `docs/superpowers/specs/2026-11-20-order-tracking-stages-quick-add-and-delete-design.md` (approved, commit 7c0f1d289). It is the authority; where this plan decides something the spec left to the builder, the decision is named below.

## Global Constraints

- Read `.claude/CLAUDE.md`, `.claude/rules/backend.md`, `.claude/rules/frontend.md` before the first task. Their rules bind every task.
- Tenant isolation: `ITenantScoped` on every new command and query (never the handler); no client tenant id; the delete, the bulk update and the counts run under the tenant filter.
- Errors are `Result` values from `OrderTrackingErrors`, never thrown. `StageInUse` goes; `DuplicateName` stays.
- Validators in their own file. API handlers are named `internal static` methods with XML doc comments (no `&`, `<`, `>` in published text).
- The migration drops `ProductionStages.IsActive` and adds `TrackedOrderLines.RetiredStageName` (`nvarchar(100)`, `ProductionStage.NameMaxLength`, nullable). It never touches PROD: the owner runs `Manage-KuyumSmart.ps1` choice 4 later, which flags the drop as losing data (intended).
- Never hand-edit `src/angular/src/app/core/api/`; regenerate it (Task 4).
- 5122 and 4201 are the owner's: never start, stop or restart them. A backend this plan needs runs on 5123: `dotnet run -c Release --project src/backend/Api -- --urls http://localhost:5123` (Release so the owner's `dotnet watch` lock on `bin/Debug` does not stop the build; the launch profile still sets `Development`). Check the port is free first, wait for `Hosting environment: Development` and `Now listening on: http://localhost:5123` before any request (a Development start applies pending migrations to `KuyumSmartTest`), and stop it by the PID listening on 5123 after reading its command line. Never kill by process name.
- Never print or copy `.env`, `.claude/settings.local.json` or any credential.
- Never switch or create a branch, never push. Commit only through the recipe below.
- Mobile-first: the add row is reachable at 375 px with the bottom bar and the on-screen keyboard.
- Before Angular code: load the `angular-developer` skill and ask the Angular CLI MCP (`list_projects`, then `get_best_practices` with the workspace path). Before PrimeNG code: ask the PrimeNG MCP (`version`, then `get_component` for `select`, `table`, `tag`). Before .NET framework code (`ExecuteUpdateAsync` with a subquery setter, `ExecuteDeleteAsync`, `AuthorizationPolicy.CombineAsync`, `IAuthorizationService`): ask Microsoft Learn (`microsoft_docs_search`) or context7.
- Frontend rule "modernize on touch": on each Angular file a task edits, run the official migration schematics scoped with `--path` (list them with `npx ng generate @angular/core: --help`); never sweep other files.
- Every new test carries a one-line `// Fails if …` naming the production change that would break it.
- Backend tests: Docker Desktop must run (`docker info` answers), or ~250 SQL tests skip and the run still looks green. Always `--artifacts-path src/backend/Tests/bin/alt`. Frontend tests: `cd src/angular; npx ng test --watch=false` (add `--include <spec path>` for one file); CI runs in UTC, so no assertion depends on the time zone.

**Commit recipe** (Git Bash, from the repo root; `N` is the task number, `<paths>` the task's files listed in its commit step):

```bash
GITDIR="$(git rev-parse --absolute-git-dir)"
export GIT_INDEX_FILE="$(cygpath -w "$GITDIR")\\index-stages-task-N"
git read-tree HEAD
git add -A -- <paths>
git diff --cached --stat            # must list only the task's paths
git commit -F - <<'MSG'
<subject line given in the task>

<the attribution trailer your own session was told to end commit messages with>
MSG
unset GIT_INDEX_FILE
git reset -q -- <paths>             # the real index follows the new HEAD for these paths
rm -f "$GITDIR/index-stages-task-N"
```

Never `git add` into the real index.

## Decisions on what the spec left to the builder

| Left open | Decision |
| --- | --- |
| Add-only command and route | `AddProductionStageCommand(string Name) : ICommand<ProductionStageDto>, ITenantScoped`, `POST /api/order-tracking/stages/add`, in the `staff` group (`AnyTenantRolePolicy`). It takes a name and nothing else, so it cannot rename, recolour or delete. A new stage is `StageColor.Orange`, `SortOrder` 0 (nothing reads the order: every list is alphabetical). |
| Does the settings tab's own add use it? | No. The settings tab keeps `SaveProductionStage` on the owner's route; only its `isActive` goes. Both paths refuse a taken name through one helper, `ProductionStageLookup.NameTakenAsync`. |
| Route and cap of the bulk delete | `DeleteProductionStagesCommand(IReadOnlyList<int> StageIds) : ICommand<int>`, `POST /api/order-tracking/stages/delete`, owner group, answers how many stages went. Cap `DeleteProductionStagesCommandValidator.MaxStages = 1000`. The old `DELETE stages/{id:int}` and `DeleteProductionStageCommand` go: the settings tab's single-row delete sends one id. |
| How the confirmation's counts are read | `CountProductionStagePiecesQuery(IReadOnlyList<int> StageIds) : IQuery<StagePiecesDto>`, `POST /api/order-tracking/stages/pieces` (a body, not a query string: hundreds of ids pass IIS's 2048-byte query limit), owner group, read only when the confirmation opens. `StagePiecesDto(int Pieces, int OnOpenOrders)`: lines, and those on `Status == Open` orders. |
| Where the picker lives | `src/angular/src/app/features/order-tracking/stage-picker/stage-picker.ts` (`app-stage-picker`); the name fold it shares with the settings tab moves to `src/angular/src/app/features/order-tracking/stage-names.ts`. |
| The picker's look | A `p-select` with filter; the add row is a real first option whose `#item` template reads `‘P19’ aşamasını ekle` with a `pi pi-plus` icon; "Aşama verilmemiş" (id 0) follows it in both places. The drawer's `showClear` × is replaced by that option, which is also how a drawer clears a deleted stage's name. |
| The grey tag's severity | `secondary`, through `pieceStageTag(line)` in `order-labels.ts`: a piece with a name and no `stageId` is grey whatever colour the stage had. |
| How the bulk update copies each name | One `ExecuteUpdateAsync` on the stages' pieces: `RetiredStageName` is set from a correlated subquery on `ProductionStages` by the piece's `ProductionStageId`, and `ProductionStageId` is set to null in the same statement (SQL Server reads every right-hand side before the row changes). Then `ExecuteDeleteAsync` on the stages. Both inside `ExecuteInTransactionAsync`. |

## Review Focus

1. **A name added twice at once, or a picker whose list is stale.** Expected: the second add gets `DuplicateName`, and the picker selects the existing stage — never a second stage, never an empty box. Pinned in Task 3 (`ATakenName_IsRefused_AndTheStageStaysAsItWas`) and Task 5 (`picks the existing stage when the name was taken meanwhile`).
2. **An open order's piece on a deleted stage.** Expected: the row shows its grey name, never "Aşama verilmemiş"; the "Aşama verilmemiş" filter passes it over; the report counts it in no row. Pinned in Task 1 (filter, read model, report) and Task 4 (grey tag).
3. **A stage renamed, then deleted.** Expected: the pieces keep the name the stage had when it went, not the one they were given. Pinned in Task 2 (`ARenamedStage_LeavesTheNameItHadWhenDeleted`).
4. **An old link or bookmark naming a deleted stage (`?stage=77`).** Expected: the list opens without error, the box reads "1 aşama", the list is empty. Pinned in Task 4 (`reads a stage the address names but the tenant deleted as a count`).
5. **The header checkbox after a search.** Expected: it ticks every row the search matches across pages, and a new search lets the ticks go, so "Seçilenleri sil" never deletes a row out of sight. Pinned in Task 7.

---

## File Structure

Backend (`src/backend/`):

- `Domain/OrderTracking/ProductionStage.cs` — `IsActive` goes.
- `Domain/OrderTracking/TrackedOrderLine.cs` — `RetiredStageName`, `IsAtStage`, `SetStage` clears the name.
- `Domain/OrderTracking/TrackedOrder.cs` — `SetLinesStage` asks `IsAtStage`.
- `Domain/OrderTracking/OrderTrackingErrors.cs` — `StageInUse` goes.
- `Infrastructure/Data/Configurations/TrackedOrderLineConfiguration.cs` — the column; FK comment.
- `Infrastructure/Data/Migrations/<stamp>_RetiredStageName.cs` (+ `.Designer.cs`, snapshot).
- `Infrastructure/Data/ApplicationDbContext.cs`, `Application/Common/Interfaces/IApplicationDbContext.cs` — `DbSet<TrackedOrderLine> TrackedOrderLines`.
- `Application/OrderTracking/Common/{ProductionStageLookup,OrderTrackingDtos,TrackedOrderReadModel,TrackedOrderFilter}.cs`.
- `Application/OrderTracking/Reports/{ReportInput.cs,OrderTrackingReportBuilder.cs,GetOrderTrackingReport/GetOrderTrackingReportQuery.cs}`.
- `Application/OrderTracking/Setup/AddProductionStage/` (new), `DeleteProductionStages/` (new, replaces `DeleteProductionStage/`), `CountProductionStagePieces/` (new), `SaveProductionStage/`, `GetOrderTrackingSetup/`.
- `Application/OrderTracking/Orders/{SetLinesStage,SetLineStage}/` — the lookup's new name.
- `Api/Endpoints/OrderTracking.cs` — three routes in, one out.
- `Api/Resources/Localization/AppTranslations.{tr,en,de}.json`.
- Tests: `Tests/OrderTracking/{SetLinesStageTests,StageColorTests,GetOrderTrackingReportTests,OrderTrackingReportBuilderTests,TrackedOrderListFilterTests,OrderTrackingSyncTests,OrderChangesTests}.cs` (edited), `DeleteProductionStagesTests.cs` (renamed from `DeleteProductionStageTests.cs`), `StageDeletionMigrationTests.cs`, `AddProductionStageTests.cs`, `ProductionStageRoutesTests.cs` (new), `TestSupport/{OwnDatabase.cs,RetiredStages.cs}`.

Frontend (`src/angular/`):

- `src/app/core/api/` — regenerated only.
- `src/app/features/order-tracking/stage-names.ts` (new), `stage-picker/stage-picker.{ts,spec.ts}` (new).
- `src/app/features/order-tracking/{order-labels.ts,order-labels.spec.ts,order-tracking-lookups.ts,order-tracking-lookups.spec.ts}`.
- `src/app/features/order-tracking/order-list/order-list.{ts,html,spec.ts}`, `order-detail/order-detail.{ts,html,spec.ts}`, `order-settings/stages-tab/stages-tab.{ts,spec.ts}`.
- `src/app/features/order-tracking/{customer-list/customer-list.{ts,html,spec.ts},dhl-parcels/dhl-parcels.{ts,html,spec.ts},order-entry/order-entry.{ts,html}}` — the drawer's `[stages]` binding goes.
- `public/assets/i18n/{tr-TR,en-US,de-DE}.json`.

Docs: `docs/order-tracking/ORDER-TRACKING.md` through the `update-reference` skill.

---

### Task 1: A stage has no "Kullanımda"; a piece keeps a deleted stage's name

Domain, migration, and every reader of a piece's stage (read model, list filter, report). The delete itself is Task 2; here the tests put a name on a piece directly.

**Files:**
- Modify: `src/backend/Domain/OrderTracking/ProductionStage.cs`, `TrackedOrderLine.cs` (`SetStage` ~196), `TrackedOrder.cs` (`SetLinesStage` ~963, `SetLineStage` doc ~841)
- Modify: `src/backend/Infrastructure/Data/Configurations/TrackedOrderLineConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Migrations/<stamp>_RetiredStageName.cs` (+ Designer, snapshot)
- Modify: `src/backend/Application/OrderTracking/Common/ProductionStageLookup.cs`, `OrderTrackingDtos.cs` (`TrackedOrderLineDto` doc, `ProductionStageDto` ~192), `TrackedOrderReadModel.cs` (`Line` ~270), `TrackedOrderFilter.cs` (`WithoutStage` doc ~57, `StagesAsked` ~390, `Piece` ~421-436)
- Modify: `src/backend/Application/OrderTracking/Reports/ReportInput.cs` (`ReportLine`), `OrderTrackingReportBuilder.cs` (`Stages` ~264), `GetOrderTrackingReport/GetOrderTrackingReportQuery.cs` (~65)
- Modify: `src/backend/Application/OrderTracking/Setup/SaveProductionStage/SaveProductionStageCommand.cs`, `GetOrderTrackingSetup/GetOrderTrackingSetupQuery.cs`, `Orders/SetLinesStage/SetTrackedOrderLinesStageCommand.cs`, `Orders/SetLineStage/SetTrackedOrderLineStageCommand.cs`
- Create: `src/backend/Tests/TestSupport/RetiredStages.cs`, `src/backend/Tests/OrderTracking/StageDeletionMigrationTests.cs`
- Modify: `src/backend/Tests/TestSupport/OwnDatabase.cs`; tests `SetLinesStageTests`, `StageColorTests`, `TrackedOrderListFilterTests`, `GetOrderTrackingReportTests`, `OrderTrackingReportBuilderTests`, `DeleteProductionStageTests`, `OrderTrackingSyncTests`, `OrderChangesTests`

**Interfaces:**
- Produces: `ProductionStage.Create(string name, int sortOrder, StageColor color)`, `ProductionStage.Update(string name, int sortOrder, StageColor color)`.
- Produces: `TrackedOrderLine.RetiredStageName : string?` (private set), `internal bool TrackedOrderLine.IsAtStage(int? stageId)`.
- Produces: `ProductionStageDto(int Id, string Name, int SortOrder, StageColor Color)`; `SaveProductionStageCommand(int? Id, string Name, int SortOrder, StageColor Color)`.
- Produces: `ProductionStageLookup.NameAsync(IApplicationDbContext context, int? stageId, CancellationToken ct) : Task<Result<string?>>` (was `ActiveNameAsync`).
- Produces: `ReportLine(..., int? StageId, DateTimeOffset? StageSetAt, bool OnDeletedStage = false)`.
- Produces (tests): `RetiredStages.OnDeletedStageAsync(this ApplicationDbContext db, int lineId, string stageName) : Task` — sets the name and nulls `ProductionStageId` through `Set<TrackedOrderLine>().IgnoreAutoIncludes()…ExecuteUpdateAsync`; `OwnDatabase.ExecuteAsync(string sql) : Task`, `OwnDatabase.ReadStringsAsync(string sql) : Task<List<string>>` (moved from `StageColorTests`' private helpers).

- [ ] **Step 1: Write the failing tests**

`SetLinesStageTests.cs` (replace `ARetiredStage_IsRefused`; keep the others, minus the `true` argument):

```csharp
[RequiresDockerFact]
public async Task NoStage_ForAPieceOnADeletedStage_ClearsTheName_AndRecordsAStep()
// Arrange: order 1 saved; db.OnDeletedStageAsync(line, "03/11 PUNTA").
// Act: SetTrackedOrderLinesStageCommand([line], null).
// Assert: result.Value == new SetLinesStageResult(1, 0);
//   piece.RetiredStageName is null; piece.StageSetAt is null;
//   order.Events.Last().Kind == TrackedOrderEventKind.StageChanged; order.LastActivityAt == Now.
// Fails if: SetLinesStage still skips on ProductionStageId == null alone.

[RequiresDockerFact]
public async Task AStage_ForAPieceOnADeletedStage_ReplacesTheName()
// Act through SetTrackedOrderLineStageCommand(orderId, lineId, stageId) — the drawer's.
// Assert: ProductionStageId == stageId; RetiredStageName is null; StageSetAt == Now.
// Fails if: SetStage leaves RetiredStageName behind.

[RequiresDockerFact]
public async Task NoStage_ForAPieceWithNone_IsNoStep()
// Assert: the order's Events count is unchanged after SetTrackedOrderLinesStageCommand([line], null).
// Fails if: IsAtStage(null) answers false for a piece with no stage and no name.

[RequiresDockerFact]
public async Task AStageThatIsGone_IsRefused()
// SetTrackedOrderLinesStageCommand([line], int.MaxValue) → Error == OrderTrackingErrors.StageNotFound.
// Fails if: NameAsync stops refusing an id the tenant has no stage for.
```

`TrackedOrderListFilterTests.cs`:

```csharp
/// <summary>A piece whose stage was deleted is not "no stage yet": it reads the stage's name, with no colour.</summary>
[RequiresDockerFact]
public async Task APieceOnADeletedStage_IsNotStageless_AndReadsTheName()
{
    var tenant = await TenantAsync();
    int necklace;
    await using (var write = fixture.CreateContext(tenant.User))
    {
        var emel = await write.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
        necklace = emel.Lines.Single(l => l.CatalogProductId == tenant.TasmaKolye).Id;
        await write.OnDeletedStageAsync(necklace, "03/11 PUNTA");
    }

    // Fails if: the filter's "no stage yet" still reads ProductionStageId alone.
    Assert.Equal("2", await NumbersAsync(tenant, new() { WithoutStage = true, ProductKindId = tenant.Kolye }));
    // Fails if: TrackedOrderReadModel.Line drops the fallback to RetiredStageName.
    var line = (await ListAsync(tenant, new())).Single(o => o.Number == 1).Lines.Single(l => l.Id == necklace);
    Assert.Equal(("03/11 PUNTA", (int?)null, (StageColor?)null), (line.StageName, line.StageId, line.StageColor));
}
```

and in `AnUnsetStageFilter_LeavesTheStageOutOfTheStatement` add `Assert.Contains("RetiredStageName", Sql(new() { WithoutStage = true }));`.

`OrderTrackingReportBuilderTests.cs` (the `Line` helper gains `bool onDeletedStage = false`, passed last):

```csharp
[Fact]
public void Stages_CountAPieceOnADeletedStage_InNoRow()
// Input: one open order, lines [Line(onDeletedStage: true), Line()]; stages [new ReportStage(1, "Cila")].
// Assert: report.Now.Stages == [new ReportStageDto(1, "Cila", 0, null), new ReportStageDto(null, null, 1, null)].
// Fails if: the "aşamasız" row still sums every line with no StageId.
```

`GetOrderTrackingReportTests.cs`:

```csharp
[RequiresDockerFact]
public async Task TheReport_ReadsAPieceOnADeletedStage_AsOnNoRow()
// Arrange: tenant, stage "Cila", one open order of one piece; db.OnDeletedStageAsync(piece, "03/11 PUNTA").
// Assert: Assert.DoesNotContain(report.Now.Stages, s => s.StageId is null).
// Fails if: the query stops projecting l.RetiredStageName != null into ReportLine.OnDeletedStage.
```

`StageDeletionMigrationTests.cs` (`[Collection(SqlServerCollection.Name)]`, `private const string Before = "20261105151241_DhlParcelsSetAside";` — re-read with `ls src/backend/Infrastructure/Data/Migrations`; it is the migration just before `RetiredStageName`):

```csharp
[RequiresDockerFact]
public async Task TheMigration_KeepsAStageTurnedOff_AsAnOrdinaryStage()
// OwnDatabase.MigratedToAsync(fixture, Before); ExecuteAsync:
//   ALTER TABLE [ProductionStages] NOCHECK CONSTRAINT ALL;
//   INSERT ([TenantId],[Name],[SortOrder],[Color],[IsActive],[Created]) VALUES (7,N'01/11 PUNTA',0,1,0,SYSDATETIMEOFFSET()),
//                                                                         (7,N'P18',1,1,1,SYSDATETIMEOFFSET());
// Migrate to the latest.
// Assert: ReadStringsAsync("SELECT [Name] FROM [ProductionStages] ORDER BY [Name]") == ["01/11 PUNTA", "P18"];
//   ReadStringsAsync("SELECT [name] FROM sys.columns WHERE object_id = OBJECT_ID(N'TrackedOrderLines') AND [name] = N'RetiredStageName'") == ["RetiredStageName"].
// Fails if: the migration deletes the stages that were turned off (the owner chose to leave them).

[RequiresDockerFact]
public async Task TakingTheMigrationBack_TurnsEveryStageOn()
// Migrate to the latest; insert (7, N'P18', 0, 1, SYSDATETIMEOFFSET()) without IsActive; MigrateAsync(Before).
// Assert: ReadStringsAsync("SELECT CONCAT([Name], N' ', CAST([IsActive] AS int)) FROM [ProductionStages]") == ["P18 1"].
// Fails if: Down re-adds IsActive with EF's generated defaultValue: false.
```

Then fix the compile of the existing tests: drop the `isActive` argument from every `ProductionStage.Create` / `SaveProductionStageCommand` (`DeleteProductionStageTests`, `GetOrderTrackingReportTests`, `OrderChangesTests`, `OrderTrackingSyncTests`, `SetLinesStageTests`, `StageColorTests`, `TrackedOrderListFilterTests`); in `StageColorTests.TakingTheMigrationBack_MarksOnlyGreenReadyToShip` drop `[IsActive]` and its values from the INSERT that runs at the latest migration, and switch both its tests to `OwnDatabase.ExecuteAsync`/`ReadStringsAsync`.

- [ ] **Step 2: Run the tests to see them fail**

Run: `dotnet build src/backend/Tests --artifacts-path src/backend/Tests/bin/alt`
Expected: compile errors on `RetiredStageName`, `OnDeletedStage`, `ProductionStage.Create` with three arguments.

- [ ] **Step 3: Change the domain**

- `ProductionStage`: remove `IsActive`; `Create(string name, int sortOrder, StageColor color)`, `Update(string name, int sortOrder, StageColor color)`. Its `<remarks>`: deleted at any time; the pieces on it keep its name (`TrackedOrderLine.RetiredStageName`).
- `TrackedOrderLine`: `public string? RetiredStageName { get; private set; }` with a `<summary>` saying it is the name of the stage the piece stood on when the tenant deleted it, written by the delete and cleared by `SetStage`, null while the stage exists (its name is read live then and follows a rename). `internal bool IsAtStage(int? stageId)`: `ProductionStageId == stageId`, and for `null` also no `RetiredStageName`. `SetStage` also sets `RetiredStageName = null`; `StageSetAt` keeps its rule.
- `TrackedOrder.SetLinesStage`: `moving` is the named pieces with `!l.IsAtStage(stageId)`; its doc says a piece holding a deleted stage's name is not at "none".

- [ ] **Step 4: Change the mapping and add the migration**

`TrackedOrderLineConfiguration`: `builder.Property(l => l.RetiredStageName).HasMaxLength(ProductionStage.NameMaxLength);`; the stage FK stays `Restrict`, its comment now says the delete moves the pieces off first (`DeleteProductionStagesCommand`).

Run (repo root; add `--configuration Release` if the build stops on MSB3027):

```powershell
dotnet ef migrations add RetiredStageName --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```

Read the generated file: `Up` drops `ProductionStages.IsActive` and adds `TrackedOrderLines.RetiredStageName nvarchar(100) NULL`, nothing else. Edit `Down` so the re-added `IsActive` has `defaultValue: true`. Then `dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api` (the test database; same Release note).

- [ ] **Step 5: Change the readers**

- `ProductionStageLookup.ActiveNameAsync` → `NameAsync`, without the `IsActive` test; both set-stage handlers call it.
- `ProductionStageDto` loses `IsActive`; `GetOrderTrackingSetupQuery`'s projection follows. `SaveProductionStageCommand` loses `IsActive` (summary: "Adds a production stage, or renames or recolours one").
- `TrackedOrderReadModel.Line`: name is `stage?.Name ?? line.RetiredStageName`; id and colour stay the live stage's (null after a delete). `TrackedOrderLineDto` doc says so.
- `TrackedOrderFilter`: `WithoutStage` doc: no stage and no deleted stage's name. Replace `StagesAsked` with the plain id list; the stage test of `Piece` reads `!narrowsStage || stageIds.Contains(l.ProductionStageId) || (withoutStage && l.ProductionStageId == null && l.RetiredStageName == null)`.
- `ReportLine` gains `bool OnDeletedStage = false` last; the query projects `l.RetiredStageName != null`; `OrderTrackingReportBuilder.Stages` sums the unstaged row over `byStage[null].Where(l => !l.OnDeletedStage)`; its doc says a piece on a deleted stage is in no row.

- [ ] **Step 6: Run the tests to see them pass**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~KuyumSmart.Tests.OrderTracking|FullyQualifiedName~KuyumSmart.Tests.Common"`
Expected: PASS, with the SQL tests run (not skipped).

- [ ] **Step 7: Commit**

Paths: `src/backend/Domain/OrderTracking src/backend/Infrastructure/Data src/backend/Application/OrderTracking src/backend/Tests/OrderTracking src/backend/Tests/TestSupport`. Subject: `feat(order-tracking): a stage has no on/off switch, and a piece keeps the name of a deleted stage`.

---

### Task 2: Delete any stages, one or many, quietly; the counts for the confirmation

**Files:**
- Modify: `src/backend/Application/Common/Interfaces/IApplicationDbContext.cs` (~94), `src/backend/Infrastructure/Data/ApplicationDbContext.cs` (~123)
- Delete: `src/backend/Application/OrderTracking/Setup/DeleteProductionStage/DeleteProductionStageCommand.cs`
- Create: `src/backend/Application/OrderTracking/Setup/DeleteProductionStages/DeleteProductionStagesCommand.cs`, `DeleteProductionStagesCommandValidator.cs`
- Create: `src/backend/Application/OrderTracking/Setup/CountProductionStagePieces/CountProductionStagePiecesQuery.cs`, `CountProductionStagePiecesQueryValidator.cs`
- Modify: `src/backend/Domain/OrderTracking/OrderTrackingErrors.cs` (`StageInUse` ~284 goes)
- Modify: `src/backend/Api/Endpoints/OrderTracking.cs` (owner group ~368-378; handler ~803)
- Rename + rewrite: `src/backend/Tests/OrderTracking/DeleteProductionStageTests.cs` → `DeleteProductionStagesTests.cs` (a plain file move, never `git mv`: that stages into the real index; the commit recipe's `git add -A` records the rename)

**Interfaces:**
- Consumes: `TrackedOrderLine.RetiredStageName`, `ProductionStage.Create(name, sortOrder, color)` (Task 1).
- Produces: `DbSet<TrackedOrderLine> TrackedOrderLines { get; }` on `IApplicationDbContext` (`=> Set<TrackedOrderLine>()`; the interface comment names the stage delete as its reason, as `TrackedOrderLineChoices` names the mapping change).
- Produces: `public sealed record DeleteProductionStagesCommand(IReadOnlyList<int> StageIds) : ICommand<int>, ITenantScoped;` — answers how many stages went; none found → `OrderTrackingErrors.StageNotFound`.
- Produces: `DeleteProductionStagesCommandValidator.MaxStages = 1000`; rules: `StageIds` not empty, at most `MaxStages` (message `localizer.Format("Validation.OrderTracking.StageIds.TooMany", MaxStages)`), no id twice, each > 0, `WithName(localizer["PropertyName.Stages"])`.
- Produces: `public sealed record StagePiecesDto(int Pieces, int OnOpenOrders);` (summary: lines, as the list ticks them — not the report's quantities) and `public sealed record CountProductionStagePiecesQuery(IReadOnlyList<int> StageIds) : IQuery<StagePiecesDto>, ITenantScoped;` with a validator holding the same rules (reusing `MaxStages`).
- Produces (API, owner group, `TenantAdminPolicy`): `POST stages/delete` → handler `DeleteProductionStages(ISender, DeleteProductionStagesCommand, CancellationToken)`, `Produces<int>(200)`, validation problem, 404. `POST stages/pieces` → handler `CountProductionStagePieces(ISender, CountProductionStagePiecesQuery, CancellationToken)`, `Produces<StagePiecesDto>(200)`, validation problem. `DELETE stages/{id:int}` and its handler go.

- [ ] **Step 1: Write the failing tests** (`DeleteProductionStagesTests.cs`; keep `TheSetup_ListsTheStagesAlphabetically` and `AStageNoPieceStandsOn_IsDeleted`, drop `AStageAPieceStandsOn_IsRefused_AndStays`)

```csharp
[RequiresDockerFact]
public async Task AStagePiecesStandOn_IsDeleted_AndThePiecesKeepItsName()
// Arrange: stage "P18"; order's piece moved onto it at Now (SetTrackedOrderLinesStageCommand).
// Act: DeleteProductionStagesCommand([stageId]) at a later clock.
// Assert: result.Value == 1; the stage is gone; piece.ProductionStageId is null;
//   piece.RetiredStageName == "P18"; piece.StageSetAt == Now.
// Fails if: the handler deletes without the bulk update (the FK refuses) or nulls StageSetAt.

[RequiresDockerFact]
public async Task TheDelete_WritesNoStep_AndMovesNoOrdersLastActivity()
// Assert, before vs after: order.Events.Count, order.LastActivityAt and order.LastModified unchanged.
// Fails if: the delete goes through TrackedOrder.SetLinesStage or SaveChanges on the orders.

[RequiresDockerFact]
public async Task ARenamedStage_LeavesTheNameItHadWhenDeleted()
// "P18" with a piece; SaveProductionStageCommand(id, "P18 bitti", 0, Orange); delete.
// Assert: piece.RetiredStageName == "P18 bitti".
// Fails if: the name is copied when the stage is set rather than when it goes.

[RequiresDockerFact]
public async Task SeveralStages_EachLeaveTheirOwnName()
// "P18" and "Cila", a piece on each; DeleteProductionStagesCommand([p18, cila]).
// Assert: result.Value == 2; the pieces read "P18" and "Cila" respectively.
// Fails if: the bulk update writes one name to every piece.

[RequiresDockerFact]
public async Task NoStageFound_IsRefused()
// DeleteProductionStagesCommand([int.MaxValue]) → Error == OrderTrackingErrors.StageNotFound.

[RequiresDockerFact]
public async Task AnotherTenantsStage_IsNeitherDeletedNorItsPiecesTouched()
// Tenant A: stage + piece on it. Tenant B: its own stage + piece.
// As B: DeleteProductionStagesCommand([bStage, aStage]) → result.Value == 1.
// As A: A's stage exists; A's piece still has ProductionStageId == aStage and RetiredStageName null.
// As B: B's piece reads its stage's name.
// Fails if: the bulk update or the delete leaves the tenant filter (Set<>().IgnoreQueryFilters(), raw SQL).

[RequiresDockerFact]
public async Task TheCount_IsPieces_AndThoseOnOpenOrders()
// On one stage: an open order's piece of Quantity 3, another open order's piece, a delivered order's piece,
// a piece moved there before its order was cancelled. Tenant B's piece on its own stage, B's id also sent.
// Assert: CountProductionStagePiecesQuery([stage, bStage]) == new StagePiecesDto(4, 2).
// Fails if: it sums Quantity (6, 4), ignores Status, or counts another tenant's pieces.

[Fact]
public void TheDelete_TakesOneToAThousandStages_EachOnce()
// DeleteProductionStagesCommandValidator: [] and 1001 ids and [3, 3] have errors for StageIds; [3] has none.
// Same for CountProductionStagePiecesQueryValidator.
```

- [ ] **Step 2: Run them to see them fail**

Run: `dotnet build src/backend/Tests --artifacts-path src/backend/Tests/bin/alt`
Expected: compile errors on `DeleteProductionStagesCommand`, `CountProductionStagePiecesQuery`.

- [ ] **Step 3: Implement**

- The `TrackedOrderLines` set (interface + context). Then `dotnet ef migrations has-pending-model-changes --project src/backend/Infrastructure --startup-project src/backend/Api` reports none.
- `DeleteProductionStagesCommandHandler(IApplicationDbContext context)`: inside `context.ExecuteInTransactionAsync<int>(…)`: the bulk update described in the decisions table on `context.TrackedOrderLines.IgnoreAutoIncludes()` where `ProductionStageId` is one of the ids; then `context.ProductionStages.Where(s => ids.Contains(s.Id)).ExecuteDeleteAsync(ct)`; zero → `StageNotFound`. No order is loaded, no step recorded. Its `<summary>`: deleted with the pieces on it, which keep its name; quiet — no history line, no order's last activity moves.
- `CountProductionStagePiecesQueryHandler`: over `context.TrackedOrders.SelectMany(o => o.Lines, (o, l) => new { o.Status, l.ProductionStageId })`, the lines on the ids, and of those the `TrackedOrderStatus.Open` ones.
- Remove `OrderTrackingErrors.StageInUse`.
- Endpoints as in the Interfaces block; XML docs: `/// <summary>Delete production stages</summary>` with remarks (the pieces keep the stage's name, grey; no order's history or last activity changes) and `/// <returns>How many stages were deleted.</returns>`; `/// <summary>Count the pieces standing on production stages</summary>` with remarks (read for the delete's confirmation; lines, and those on open orders).

- [ ] **Step 4: Run the tests to see them pass**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~KuyumSmart.Tests.OrderTracking|FullyQualifiedName~KuyumSmart.Tests.Common|FullyQualifiedName~KuyumSmart.Tests.Tenancy"`
Expected: PASS.

- [ ] **Step 5: Commit**

Paths: `src/backend/Application/Common/Interfaces/IApplicationDbContext.cs src/backend/Infrastructure/Data/ApplicationDbContext.cs src/backend/Application/OrderTracking/Setup src/backend/Domain/OrderTracking/OrderTrackingErrors.cs src/backend/Api/Endpoints/OrderTracking.cs src/backend/Tests/OrderTracking`. Subject: `feat(order-tracking): the owner deletes any production stages at once, and is told how many pieces stand on them`.

---

### Task 3: Every tenant role adds a stage by its name

**Files:**
- Create: `src/backend/Application/OrderTracking/Setup/AddProductionStage/AddProductionStageCommand.cs`, `AddProductionStageCommandValidator.cs`
- Modify: `src/backend/Application/OrderTracking/Common/ProductionStageLookup.cs`, `Setup/SaveProductionStage/SaveProductionStageCommand.cs`
- Modify: `src/backend/Api/Endpoints/OrderTracking.cs` (`staff` group, beside `lines/stage` ~156)
- Create: `src/backend/Tests/OrderTracking/AddProductionStageTests.cs`, `src/backend/Tests/OrderTracking/ProductionStageRoutesTests.cs`

**Interfaces:**
- Produces: `public sealed record AddProductionStageCommand(string Name) : ICommand<ProductionStageDto>, ITenantScoped;` — answers the new stage (`Orange`, `SortOrder` 0, name trimmed); a taken name → `OrderTrackingErrors.DuplicateName` (409).
- Produces: `AddProductionStageCommandValidator`: `Name` not empty, at most `ProductionStage.NameMaxLength`, `WithName(localizer["PropertyName.Name"])`.
- Produces: `ProductionStageLookup.NameTakenAsync(IApplicationDbContext context, string name, int? exceptId, CancellationToken ct) : Task<bool>`; `SaveProductionStageCommandHandler` uses it in place of its inline test.
- Produces (API, `staff` group, `AnyTenantRolePolicy`): `POST stages/add` → handler `AddProductionStage(ISender sender, AddProductionStageCommand command)`, `Produces<ProductionStageDto>(200)`, validation problem, 409. XML doc `/// <summary>Add a production stage by its name</summary>`; remarks: every tenant role adds one from the stage pickers; renaming, recolouring and deleting stay the owner's; a taken name is refused.
- Consumed by Task 4's client: `addProductionStage(body: AddProductionStageCommand): Observable<ProductionStageDto>`.

- [ ] **Step 1: Write the failing tests**

`AddProductionStageTests.cs` (`[Collection(SqlServerCollection.Name)]`):

```csharp
[RequiresDockerFact]
public async Task TheQuickAdd_AddsAnOrangeStage_AndAnswersIt()
// AddProductionStageCommand("  P19 ") → result.Value == new ProductionStageDto(id, "P19", 0, StageColor.Orange); stored so.
// Fails if: the name is stored untrimmed or the answer is not the stored stage.

[RequiresDockerFact]
public async Task ATakenName_IsRefused_AndTheStageStaysAsItWas()
// Existing ("P18", Teal). AddProductionStageCommand("p18") → Error == OrderTrackingErrors.DuplicateName;
// the stage still reads ("P18", Teal) and the tenant has one stage.
// Fails if: the add path updates or upserts the stage it collides with.

[RequiresDockerFact]
public async Task ANameAnotherTenantHolds_IsFree()
// Tenant A holds "P19"; tenant B adds "P19" → success.

[RequiresDockerFact]
public async Task ARenameOntoATakenName_IsStillRefused()
// SaveProductionStageCommand(cilaId, "P18", 0, Orange) with "P18" present → DuplicateName.
// Fails if: Save stops asking NameTakenAsync with its own id excepted.

[Fact]
public void ABlankOrOverlongName_IsRefused()
// Validator: "   " and new string('x', 101) have errors for Name; "P19" has none.
```

`ProductionStageRoutesTests.cs` (no database; the route table and `App()` copied from `DhlRoutesTests`):

```csharp
[Fact] public async Task AddingAStage_IsEveryTenantRoles()
// PoliciesOfAsync("POST", "/api/order-tracking/stages/add") == [SecurityExtensions.AnyTenantRolePolicy].

[Theory]
[InlineData("POST", "/api/order-tracking/stages")]
[InlineData("POST", "/api/order-tracking/stages/delete")]
[InlineData("POST", "/api/order-tracking/stages/pieces")]
public async Task ChangingAndDeletingStages_IsTheOwners(string method, string route)
// == [SecurityExtensions.TenantAdminPolicy].

[Theory]
[InlineData(Roles.StoreStaff)]
[InlineData(Roles.StockOfficer)]
public async Task AStaffRole_AddsAStage_ButNeitherRenamesNorDeletesOne(string role)
// For each endpoint: AuthorizationPolicy.CombineAsync(app's IAuthorizationPolicyProvider,
//   endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()); IAuthorizationService.AuthorizeAsync(
//   new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test")), policy).
// Assert: stages/add Succeeded; stages, stages/delete, stages/pieces not.
// Fails if: the add route moves to the owner group, or save/delete move to the staff group.
```

- [ ] **Step 2: Run them to see them fail**

Run: `dotnet build src/backend/Tests --artifacts-path src/backend/Tests/bin/alt`
Expected: compile error on `AddProductionStageCommand`.

- [ ] **Step 3: Implement** the command, validator, helper and route as in the Interfaces block.

- [ ] **Step 4: Run the tests to see them pass**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~KuyumSmart.Tests.OrderTracking"`
Expected: PASS. Then the whole backend: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt` and `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt` — PASS.

- [ ] **Step 5: Commit**

Paths: `src/backend/Application/OrderTracking src/backend/Api/Endpoints/OrderTracking.cs src/backend/Tests/OrderTracking`. Subject: `feat(order-tracking): every tenant role adds a production stage by its name`.

---

### Task 4: Regenerate the client; every retired-stage screen goes

The regenerated `ProductionStageDto` has no `isActive` and `deleteProductionStage` is gone, so the client compiles only once every reader of them changes: the removal is this task, not the last one.

**Files:**
- Regenerate: `src/angular/src/app/core/api/`
- Modify: `src/angular/src/app/features/order-tracking/order-labels.ts`, `order-labels.spec.ts`
- Modify: `src/angular/src/app/features/order-tracking/order-list/order-list.{ts,html,spec.ts}` (computeds ~416-530, filter ~312-355, `#pieceStage` ~891-907)
- Modify: `src/angular/src/app/features/order-tracking/order-detail/order-detail.{ts,html,spec.ts}` (~234-256, ~534-568)
- Modify: `src/angular/src/app/features/order-tracking/order-settings/stages-tab/stages-tab.{ts,spec.ts}`

**Interfaces:**
- Consumes (generated): `ProductionStageDto { id; name; sortOrder; color }`, `SaveProductionStageCommand` without `isActive`, `addProductionStage`, `deleteProductionStages(body: DeleteProductionStagesCommand): Observable<number>`, `countProductionStagePieces(body: CountProductionStagePiecesQuery): Observable<StagePiecesDto>`.
- Produces: `pieceStageTag(line: Pick<TrackedOrderLineDto, 'stageId' | 'stageColor'>)` in `order-labels.ts` — `{ severity: 'secondary' }` when `stageId` is null, else `stageTag(line.stageColor)`.
- Produces: `OrderList.stageOptions` = `[{ id: 0, name: t('orderTracking.list.withoutStage') }, ...stages]` for the filter and (until Task 6) the bar; `stageFilterOptions`, `hasRetiredStages`, `retiredStagesAsked`, `holdsRetiredStage`, `stagesGrouped` go; `anyStage` = any stage at all.

- [ ] **Step 1: Regenerate the client against a backend on 5123**

1. Start the backend on 5123 (Global Constraints). Confirm: `curl -sf http://localhost:5123/openapi/v1.json | grep -c "stages/add"` prints 1 or more.
2. `npm run api` is wired to 5122 (`orval.config.ts`, `scripts/require-backend.mjs`), so do not run it. Write a temporary `src/angular/orval.port-5123.config.ts` that imports `./orval.config` and exports it with `input.target` set to `http://localhost:5123/openapi/v1.json`, then `cd src/angular; npx orval --config ./orval.port-5123.config.ts`. Delete the temporary config right after.
3. `git status --short src/angular` shows changes under `src/app/core/api/` only. The models hold `addProductionStageCommand.ts`, `deleteProductionStagesCommand.ts`, `countProductionStagePiecesQuery.ts`, `stagePiecesDto.ts`; `productionStageDto.ts` has no `isActive`.
4. Stop the 5123 backend by its PID.

- [ ] **Step 2: Write the failing tests**

`order-labels.spec.ts`:

```ts
it('draws a deleted stage grey, whatever colour it had', () => {
  // Fails if: pieceStageTag falls back to stageTag(null), which is orange.
  expect(pieceStageTag({ stageId: null, stageColor: null })).toEqual({ severity: 'secondary' });
});
it('draws a stage in the colour the tenant gave it', () => {
  expect(pieceStageTag({ stageId: 4, stageColor: 'Teal' })).toEqual(stageTag('Teal'));
});
```

`order-list.spec.ts` ("the stage filter": `STAGES` lose `isActive` — `[{3,'02/11 PUNTA'},{5,'03/11 PUNTA'},{9,'ESKİ PUNTA'}]`; the four retired-group tests go; the `Seams` members for them go):

```ts
it('offers "no stage yet" and every stage, in one list', () => {
  // Fails if: a stage is still filtered out of the box.
  expect(ids(render({ stages: STAGES }).stageOptions())).toEqual([0, 3, 5, 9]);
});
it('reads a stage the address names but the tenant deleted as a count', () => {
  // Fails if: the closed box goes blank for an id no stage has.
  expect(render({ stages: STAGES, query: { stage: '77' } }).stagesLabel([77])).toBe('orderTracking.list.stagesPicked');
});
```

`order-detail.spec.ts` ("a piece's stage"):

```ts
it("shows a deleted stage's name as a grey tag beside the picker", async () => {
  // A line { stageId: null, stageName: '03/11 PUNTA', stageSetAt: '2026-11-03T09:00:00Z' } on an Open order, drawn.
  // Assert: a p-tag whose text is '03/11 PUNTA' is in the piece's row, and the picker is there.
  // Fails if: the drawer reads a deleted stage's piece as having none.
});
```

`stages-tab.spec.ts`: `STAGES` lose `isActive` (four stages, all one list); the "two lists" describe becomes one test that `shown()` lists all four in Turkish order; tests that set `view` or `isActive` go; the paging and search tests stay with `view` gone.

- [ ] **Step 3: Run them to see them fail**

Run: `cd src/angular; npx ng test --watch=false`
Expected: FAIL (compile errors on `isActive`, `pieceStageTag`, `deleteProductionStage`).

- [ ] **Step 4: Implement**

- `order-labels.ts`: `pieceStageTag` as in the Interfaces block.
- `order-list`: the computeds as in the Interfaces block; the filter's `p-select` loses `[group]`, `optionGroupLabel`, `optionGroupChildren` and the footer's switch (the `notSetUp` block stays); its comment no longer speaks of old stages. `#pieceStage` uses `@let look = pieceStageTag(line);`. Drop `ToggleSwitch` only if nothing else in the file uses it (the other filters do).
- `order-detail`: `stageOptions` is every stage; `choicesWithRetired` and `stagesFor` go, the `p-select` takes `stageOptions()`. Beside it, `@if (line.stageId == null && line.stageName)` a `p-tag` with `severity="secondary"` and the name, the day after it as the list prints it (`dd.MM`).
- `stages-tab`: the view switch, its counts, the "Kullanımda" column, the strike-through, `StageView` and the two empty messages for the views go (`emptyMessage` is `orderTracking.stages.noneFound` while searching, else `orderTracking.stages.none`); `first` takes `{ search, count }`; `add` sends `{ id: null, name, sortOrder, color: 'Orange' }`; `remove(stage)` confirms as today and sends `deleteProductionStages({ stageIds: [stage.id] })` (Task 7 adds the counts). The class doc says any stage can be deleted and the pieces keep its name. Imports of `SelectButton` and `ToggleSwitch` go.

- [ ] **Step 5: Run the tests, the lint and the build**

Run: `cd src/angular; npx ng test --watch=false; npm run lint; npm run build`
Expected: PASS, no lint error, build succeeds.

- [ ] **Step 6: Commit**

Paths: `src/angular/src/app/core/api src/angular/src/app/features/order-tracking`. Subject: `feat(order-tracking): no stage is turned off any more — the list, the drawer and the settings drop the retired stages`.

---

### Task 5: One stage picker that adds the name typed

**Files:**
- Create: `src/angular/src/app/features/order-tracking/stage-names.ts`
- Create: `src/angular/src/app/features/order-tracking/stage-picker/stage-picker.ts`, `stage-picker.spec.ts`
- Modify: `src/angular/src/app/features/order-tracking/order-tracking-lookups.ts`, `order-tracking-lookups.spec.ts`
- Modify: `src/angular/src/app/features/order-tracking/order-settings/stages-tab/stages-tab.ts` (imports the fold and the max)

**Interfaces:**
- Produces (`stage-names.ts`): `export const STAGE_NAME_MAX = 100;` (`ProductionStage.NameMaxLength`) and `export const foldStageName = (text: string): string` — the fold the settings tab's search uses today (`toLocaleLowerCase('tr')`, NFD, marks dropped, `ı` → `i`), moved here.
- Produces (`OrderTrackingLookups`): `addStage(stage: ProductionStageDto): void` — writes the stage into the held setup (`setupResource.update`), kept in Turkish alphabetical order (`turkishOrder` from `note-choices.ts`); nothing is read again.
- Produces (`stage-picker.ts`): `export const NO_STAGE = 0;` and

```ts
@Component({ selector: 'app-stage-picker', host: { class: 'block' }, … })
export class StagePicker {
  /** The stage picked: an id, NO_STAGE for "Aşama verilmemiş", null while none is picked. */
  readonly value = model<number | null>(null);
  readonly disabled = input(false);
}
```

Inside: the stages are `inject(OrderTrackingLookups).setup()?.stages ?? []`. `filterText` (signal, from `(onFilter)`, reset on `(onHide)`); `addName` (computed: the trimmed text when it is 1–`STAGE_NAME_MAX` long and no stage's folded name equals its fold, else null); `options` (computed: the add row `{ id: -1, name: addName }` first when there is one, then `{ id: NO_STAGE, name: t('orderTracking.list.withoutStage') }`, then the stages); `boxValue = linkedSignal(() => this.value())` bound to the `p-select`'s `[ngModel]`; `pick(id)` from `(ngModelChange)`: the add row adds, anything else is `value.set(id)`; `adding` (signal) disables the box and shows its `loading`.

Add: `addProductionStage({ name })` → `lookups.addStage(stage)` → `value.set(stage.id)`. On a refusal whose `apiProblem(err)?.code === 'OrderTracking.Lookup.DuplicateName'`: read `getOrderTrackingSetup()`, hand it to `lookups.put(setup)`, and `value.set` the stage whose folded name matches. Any other refusal: the interceptor's toast says why, and `boxValue.set(this.value())` puts the box back. No `suppressErrors()`: the 409's toast is the reason the existing stage is picked.

The `p-select`: `optionLabel="name"`, `optionValue="id"`, `[filter]="true"`, `filterLocale="en"`, `[resetFilterOnHide]="true"`, `fluid`, the list's placeholders (`orderTracking.list.stageSearch`, `orderTracking.list.stageNone`, `orderTracking.field.stage` as placeholder and aria label); its `#item` template draws the add row as `<i class="pi pi-plus" aria-hidden="true"></i> {{ t('orderTracking.stagePicker.add', { name: option.name }) }}` and every other option as its name. Ask the PrimeNG MCP for `select`'s `onFilter`, `onHide`, `resetFilterOnHide` and `#item` before writing it.

- [ ] **Step 1: Write the failing tests**

`stage-picker.spec.ts` (state under test through seams, template overridden to `''` as `stages-tab.spec.ts` does; `OrderTrackingLookups` and `OrderTrackingService` given as fakes; stages `[{1,'Çilada'},{2,'02/11 PUNTA'}]`):

```ts
it('offers "no stage yet" first, then every stage')            // options ids [0, 1, 2]
it('offers to add a name no stage has, as the first row')       // filterText 'P19' → options[0] = { id: -1, name: 'P19' }
  // Fails if: the add row is appended after the stages.
it('offers no add row for a name a stage has, its case and Turkish marks aside')
  // 'cilada' and ' 02/11 punta ' → no option with id -1. Fails if: the comparison is exact or case-only.
it('offers no add row for a blank or over-long name')          // '   ' and 'x'.repeat(101)
it('adds the stage, takes it into the panel and picks it')
  // addProductionStage → of({ id: 42, name: 'P19', sortOrder: 0, color: 'Orange' }); filterText 'P19'; pick(-1).
  // Assert: api called with { name: 'P19' }; lookups.addStage called with the stage; value() === 42.
it('picks the existing stage when the name was taken meanwhile')
  // addProductionStage → throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'OrderTracking.Lookup.DuplicateName' } }));
  // getOrderTrackingSetup → of({ stages: [...STAGES, { id: 7, name: 'p19', … }] }); pick(-1) with 'P19'.
  // Assert: lookups.put called; value() === 7. Fails if: a 409 leaves the box empty.
it('puts the box back when the add is refused otherwise')
  // 400 → value() stays null and boxValue() === null.
it('passes a picked stage straight on')                         // pick(2) → value() === 2; api untouched.
```

`order-tracking-lookups.spec.ts`:

```ts
it('takes a stage added on the spot, in Turkish order, without asking again', async () => {
  // Setup stages [{ id: 1, name: 'Cila' }, { id: 2, name: 'Sevke hazır' }]; addStage({ id: 3, name: 'Çizim', … }).
  // Assert: setup().stages names == ['Cila', 'Çizim', 'Sevke hazır']; getOrderTrackingSetup called once.
  // Fails if: addStage reloads, or appends at the end.
});
```

- [ ] **Step 2: Run them to see them fail**

Run: `cd src/angular; npx ng test --watch=false --include src/app/features/order-tracking/stage-picker/stage-picker.spec.ts --include src/app/features/order-tracking/order-tracking-lookups.spec.ts`
Expected: FAIL (no `StagePicker`, no `addStage`).

- [ ] **Step 3: Implement** `stage-names.ts`, `addStage`, the picker; `stages-tab.ts` imports `foldStageName` and `STAGE_NAME_MAX` instead of its own `fold` and `NAME_MAX`.

- [ ] **Step 4: Run the tests, the lint and the build**

Run: `cd src/angular; npx ng test --watch=false; npm run lint; npm run build`
Expected: PASS.

- [ ] **Step 5: Commit**

Paths: `src/angular/src/app/features/order-tracking/stage-names.ts src/angular/src/app/features/order-tracking/stage-picker src/angular/src/app/features/order-tracking/order-tracking-lookups.ts src/angular/src/app/features/order-tracking/order-tracking-lookups.spec.ts src/angular/src/app/features/order-tracking/order-settings/stages-tab/stages-tab.ts`. Subject: `feat(order-tracking): a stage picker whose first row adds the name typed`.

---

### Task 6: The bar and the drawer pick through it

**Files:**
- Modify: `src/angular/src/app/features/order-tracking/order-list/order-list.{ts,html}` (bar ~1360-1390, `<app-order-detail>` ~1412)
- Modify: `src/angular/src/app/features/order-tracking/order-detail/order-detail.{ts,html,spec.ts}`
- Modify: `src/angular/src/app/features/order-tracking/customer-list/customer-list.{ts,html,spec.ts}`, `dhl-parcels/dhl-parcels.{ts,html,spec.ts}`, `order-entry/order-entry.{ts,html}`

**Interfaces:**
- Consumes: `StagePicker`, `NO_STAGE` (Task 5).
- Produces: `OrderDetail` has no `stages` input. `protected pickedStage(line: TrackedOrderLineDto): number | null` → `line.stageId ?? (line.stageName ? null : NO_STAGE)`. `setStage(line, picked: number | null)` sends `{ stageId: picked === NO_STAGE ? null : picked }`.

- [ ] **Step 1: Write the failing tests** (`order-detail.spec.ts`)

```ts
it('reads a piece on a stage as that stage, one with none as "no stage yet", one on a deleted stage as nothing picked')
  // pickedStage({ stageId: 4, stageName: 'P18' }) === 4; ({ stageId: null, stageName: null }) === NO_STAGE;
  // ({ stageId: null, stageName: '03/11 PUNTA' }) === null.
  // Fails if: a deleted stage's piece reads as "Aşama verilmemiş".
it('clears a piece\'s stage when "no stage yet" is picked')
  // setStage(line, NO_STAGE) → api.setTrackedOrderLineStage(7, 31, { stageId: null }).
  // Fails if: 0 is sent to the server as a stage id.
```

The existing `picker` helper queries `app-stage-picker`; its two tests (offered on Open/Shipped/Delivered/Returned, absent on Cancelled) stay.

- [ ] **Step 2: Run them to see them fail**

Run: `cd src/angular; npx ng test --watch=false --include src/app/features/order-tracking/order-detail/order-detail.spec.ts`
Expected: FAIL.

- [ ] **Step 3: Implement**

- Bar: `<app-stage-picker [(value)]="batchStageId" class="min-w-44 flex-1 sm:flex-none" />` in place of the `p-select`; "Aşamayı ver" stays the apply. `stageOptions` now serves the filter only.
- Drawer: `<app-stage-picker [value]="pickedStage(line)" (valueChange)="setStage(line, $event)" [disabled]="movingLine() === line.id" class="w-full sm:w-72" />`; the grey tag from Task 4 stays beside it. `stages` input, `stageOptions` and the `ProductionStageDto` import go.
- The four hosts drop `[stages]="stages()"`; `customer-list`, `dhl-parcels` and `order-entry` drop their `stages` computed when nothing else reads it; the `stages` input stubs in `customer-list.spec.ts` (~42) and `dhl-parcels.spec.ts` (~45) go.

- [ ] **Step 4: Run the tests, the lint and the build**

Run: `cd src/angular; npx ng test --watch=false; npm run lint; npm run build`
Expected: PASS.

- [ ] **Step 5: Commit**

Paths: `src/angular/src/app/features/order-tracking/order-list src/angular/src/app/features/order-tracking/order-detail src/angular/src/app/features/order-tracking/customer-list src/angular/src/app/features/order-tracking/dhl-parcels src/angular/src/app/features/order-tracking/order-entry`. Subject: `feat(order-tracking): the ticked pieces' bar and the order drawer add a stage where they pick one`.

---

### Task 7: Settings: tick stages and delete them, with the counts

**Files:**
- Modify: `src/angular/src/app/features/order-tracking/order-settings/stages-tab/stages-tab.{ts,spec.ts}`

**Interfaces:**
- Consumes: `countProductionStagePieces`, `deleteProductionStages`, `StagePiecesDto` (Task 4).
- Produces (component state): `selected = linkedSignal<string, ProductionStageDto[]>({ source: this.search, computation: () => [] })`; `protected async confirmRemoval(stages: readonly ProductionStageDto[]): Promise<void>`; `protected removalMessage(stages: readonly ProductionStageDto[], usage: StagePiecesDto): string`.

Behaviour: the `p-table` (value `shown()`, `dataKey="id"`) gains `[selection]="selected()" (selectionChange)="selected.set($event)"`, a first column with `p-tableHeaderCheckbox` (ticks every row `shown()` holds, across pages — leave `selectionPageOnly` off) and a `p-tableCheckbox` per row, each with an aria label (`orderTracking.stages.selectAll`, `orderTracking.stages.selectRow` with the name). While rows are ticked, a sticky bar at the foot (the order list's batch bar classes: `bg-content border-surface rounded-border sticky bottom-2 z-20 flex flex-wrap items-center gap-2 border p-3 shadow-lg`, aria label `orderTracking.stages.selection`) says `orderTracking.stages.selected` with the count, a text "Vazgeç" (`common.cancel`) that empties the ticks, and a danger "Seçilenleri sil" (`orderTracking.stages.deleteSelected`) that calls `confirmRemoval(selected())`. The row's trash button calls `confirmRemoval([stage])`.

`confirmRemoval`: behind a `counting` busy flag (`runBusy`), read `countProductionStagePieces({ stageIds })`; then `confirm.confirmDelete(() => api.deleteProductionStages({ stageIds }), { header, message: removalMessage(stages, usage), successMessage, onSuccess })` — header `deleteTitle` for one, `deleteManyTitle` with the count for several; success `deleted` / `deletedMany`; `onSuccess` drops the rows, empties the ticks and emits `changed`. `removalMessage`: `deleteMessage` with the name for one, `deleteManyMessage` with the count for several, then a space and `deleteUsage` with `{ pieces, open: onOpenOrders }`, or `deleteUnused` when `pieces` is 0. Ask the PrimeNG MCP for `table`'s checkbox selection before writing it.

- [ ] **Step 1: Write the failing tests** (`stages-tab.spec.ts`; the seams gain `selected`, `confirmRemoval`, `removalMessage`; `OrderTrackingService` and `ConfirmDialogHelper` are fakes recording their calls)

```ts
it('lets the ticks go when the search changes')
  // selected.set([STAGES[0]]); search.set('punta') → selected() is [].
  // Fails if: a delete could take a row the search no longer shows.
it('asks how many pieces stand on the stages before it asks to delete them')
  // countProductionStagePieces → of({ pieces: 5, onOpenOrders: 2 }); await confirmRemoval([s1, s2]).
  // Assert: countProductionStagePieces called with { stageIds: [1, 2] }; confirmDelete called once;
  //   its message contains 'orderTracking.stages.deleteManyMessage' and 'orderTracking.stages.deleteUsage';
  //   running its operation calls deleteProductionStages with { stageIds: [1, 2] }.
it('says no piece stands on them when none does')
  // removalMessage([s1], { pieces: 0, onOpenOrders: 0 }) contains 'orderTracking.stages.deleteMessage' and 'orderTracking.stages.deleteUnused'.
it('drops the deleted rows and the ticks once deleted')
  // confirmDelete's onSuccess() → rows() lacks 1 and 2; selected() is []; changed emitted once.
```

A drawn test (real template, `providePrimeNG({})`): 30 stages, 27 named `NN/11 PUNTA`, search `punta`, click the header checkbox → `selected().length === 27`. Fails if: the header box ticks only the page (`selectionPageOnly`) or the table is given every stage instead of `shown()`.

- [ ] **Step 2: Run them to see them fail**

Run: `cd src/angular; npx ng test --watch=false --include src/app/features/order-tracking/order-settings/stages-tab/stages-tab.spec.ts`
Expected: FAIL.

- [ ] **Step 3: Implement** as above.

- [ ] **Step 4: Run the tests, the lint and the build**

Run: `cd src/angular; npx ng test --watch=false; npm run lint; npm run build`
Expected: PASS.

- [ ] **Step 5: Commit**

Paths: `src/angular/src/app/features/order-tracking/order-settings/stages-tab`. Subject: `feat(order-tracking): the owner ticks stages and deletes them at once, told how many pieces stand on them`.

---

### Task 8: Localization, all six files

**Files:**
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

Backend (all three files; the three keep the same keys):

| Key | tr | en |
| --- | --- | --- |
| `OrderTracking.Stage.InUse` | remove | remove |
| `Validation.OrderTracking.StageIds.TooMany` | `Tek seferde en fazla {0} aşama seçilebilir.` | `At most {0} stages can be chosen at once.` |
| `PropertyName.Stages` | `Üretim aşamaları` | `Production stages` |

Frontend (all three files). Remove: `orderTracking.list.stageGroup.open`, `orderTracking.list.stageGroup.retired`, `orderTracking.list.stageShowRetired`, `orderTracking.stages.active`, `orderTracking.stages.viewActive`, `orderTracking.stages.viewRetired`, `orderTracking.stages.noneActive`, `orderTracking.stages.noneRetired`, `orderTracking.stages.explain.active` (both leaves). Keep `orderTracking.list.choiceGroup.*` (the notes use them). Rewrite and add:

| Key | tr | en |
| --- | --- | --- |
| `orderTracking.stagePicker.add` | `‘{{name}}’ aşamasını ekle` | `Add stage ‘{{name}}’` |
| `orderTracking.stages.none` | `Henüz aşama yok. Aşağıdan ekleyebilirsiniz.` | `No stages yet. Add one below.` |
| `orderTracking.stages.deleteMessage` | `"{{name}}" silinecek.` | `"{{name}}" will be deleted.` |
| `orderTracking.stages.deleteManyTitle` | `{{count}} aşama silinsin mi?` | `Delete {{count}} stages?` |
| `orderTracking.stages.deleteManyMessage` | `{{count}} aşama silinecek.` | `{{count}} stages will be deleted.` |
| `orderTracking.stages.deleteUsage` | `Bu silmeyle {{pieces}} ürünün aşaması kalkar; {{open}} tanesi açık siparişte. Ürünler aşamanın adını gri olarak göstermeye devam eder, açık siparişlerdekiler atölye raporunda artık sayılmaz.` | `{{pieces}} order lines lose their stage, {{open}} of them on open orders. They keep showing the stage's name in grey; those on open orders no longer count in the workshop report.` |
| `orderTracking.stages.deleteUnused` | `Silinecek aşamalarda ürün yok.` | `No order line stands on these stages.` |
| `orderTracking.stages.deletedMany` | `{{count}} aşama silindi.` | `{{count}} stages deleted.` |
| `orderTracking.stages.selected` | `{{count}} aşama seçili` | `{{count}} stages ticked` |
| `orderTracking.stages.selection` | `Seçilen aşamalar` | `Ticked stages` |
| `orderTracking.stages.deleteSelected` | `Seçilenleri sil` | `Delete ticked` |
| `orderTracking.stages.selectAll` | `Bulunan tüm aşamaları seç` | `Tick every stage found` |
| `orderTracking.stages.selectRow` | `Seç: {{name}}` | `Tick: {{name}}` |

The counts are lines, as the list's bar counts them ("ürün" in tr, "order lines" in en), never the report's "parça" quantities. German follows the en meaning in the register of the de file's existing stage keys ("Stufe", "Bestellpositionen"). `orderTracking.stages.help` loses nothing it says.

- [ ] **Step 1: Edit the six files**, then check: every key the order-tracking templates and components name exists in all three frontend files (grep each new key across the three), and none removed is still named (`grep -rn "stageShowRetired\|stages.viewActive\|stages.active'\|stageGroup" src/angular/src/app` prints nothing).

- [ ] **Step 2: Run**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~KuyumSmart.Tests.Common"` and `cd src/angular; npm run build`
Expected: PASS (`TheThreeTranslationFiles_DeclareTheSameKeys` included).

- [ ] **Step 3: Commit**

Paths: `src/backend/Api/Resources/Localization src/angular/public/assets/i18n`. Subject: `feat(order-tracking): the words for adding stages on the spot and deleting them, in all three languages`.

---

### Task 9: Reference doc and the whole-branch check

**Files:**
- Modify (through the skill): `docs/order-tracking/ORDER-TRACKING.md` (stage bullets ~495-505, the ticked-pieces bullet ~338, access ~540) and whatever else the skill names.

- [ ] **Step 1: Run the `update-reference` skill** for this feature. The doc must say: any stage is deleted (one or many, `POST stages/delete`, cap 1000), its pieces keep its name grey (`RetiredStageName`), quietly (no history line, no last activity); "aşamasız" means no stage and no deleted stage's name, and a piece on a deleted stage is counted in no report row; every tenant role adds a stage by name (`POST stages/add`), renaming, recolouring and deleting stay `TenantAdmin`'s; the "Kullanımda" switch and the "Eski aşamaları da göster" switch are gone. The `SortOrder` sentence (~496, "only the order they were added in") is corrected: a stage added on the spot carries 0, and nothing reads it for order.

- [ ] **Step 2: Done means**

```powershell
dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt
dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt
cd src/angular; npm run lint; npm run build; npx ng test --watch=false
```

Expected: all green, with the SQL tests run (Docker up).

- [ ] **Step 3: Check the roles against the API, not the screen**

Start the backend on 5123. With a cookie jar in the scratchpad, sign in through `POST /api/Users/login` as `KUYUMSMART_STORESTAFF_EMAIL`, then as `KUYUMSMART_STOCKOFFICER_EMAIL` (password `KUYUMSMART_SHARED_PASSWORD`; build the JSON body from the environment variables and pipe it to `curl`, never echo it). Each: `POST /api/order-tracking/stages/add` → 200; `POST /api/order-tracking/stages` → 403; `POST /api/order-tracking/stages/delete` → 403; `POST /api/order-tracking/stages/pieces` → 403. Then as `KUYUMSMART_TENANTADMIN_EMAIL`, `stages/pieces` then `stages/delete` for the stages the check added → 200. Stop the 5123 backend by its PID.

- [ ] **Step 4: Look at it on a phone's width**

The local frontend talks to 5122 only (`environment.local.ts`), so this step uses the owner's 4201 and 5122 only if both already answer and `curl -s http://localhost:5122/openapi/v1.json` lists `stages/add`; never start, stop or restart them. If either condition fails, report the step as not done and why. Otherwise, signed in as `StoreStaff` (Playwright, 375×667, then 375×420 to stand in for the on-screen keyboard): tick two pieces, open the bar's picker, type a new name — the add row is first and reachable; tap it — the box reads the new stage; "Aşamayı ver" moves both pieces. Open a piece's drawer, add another name — it applies at once. As `TenantAdmin` in the settings: search, tick with the header box, "Seçilenleri sil" shows the counts; confirm; the list shows the pieces' names in grey and "Aşama verilmemiş" does not find them. Delete the stages the check added.

- [ ] **Step 5: Commit**

Paths: `docs/order-tracking/ORDER-TRACKING.md` and any other file the skill changed. Subject: `docs(order-tracking): stages are added on the spot and deleted, their pieces keep the name`.
