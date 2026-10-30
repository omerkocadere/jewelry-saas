# Order-tracking line choices — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A piece's choices (figure, chain, size, plating, stone, design, unmapped ikas options) become rows of a new
tenant-keyed table, so the order list filters by chain type, size and figure per tenant on an index, and no value is
ever stored joined.

**Architecture:** `TrackedOrderLineChoice` (child of `TrackedOrderLine`, cascade) replaces six text columns and two
JSON lists. `TrackedOrderLines` gains `TenantId`; composite FKs `(TenantId, …)` make a wrong tenant number a database
error. One migration converts the stored values with a count guard before it drops anything.

**Tech Stack:** .NET 10 / C# 14, EF Core 10 (SQL Server 2022, compatibility 160 — no `json` type), MediatR,
FluentValidation, xUnit + Testcontainers; Angular 22 (signals, Signal Forms, PrimeNG 22), Vitest; Orval.

**Spec:** `docs/superpowers/specs/2026-10-29-order-tracking-line-choices-design.md` — read it first; this plan does
not repeat its reasons.

## Global Constraints

- Branch `feat/order-tracking`, the shared working tree. **Never switch branch. Never commit** unless the user asks;
  every "Checkpoint" step below means: build/tests green, nothing staged.
- Ports 5122 and 4201 are the user's: do not use them. Second backend on 5123+ (check `netstat` first; another
  session may hold one), close it by PID.
- Build and test with `--artifacts-path src/backend/Tests/bin/alt` (alt2 if a running 5123 locks alt). Docker Desktop
  must run: a test run is green only with **0 skipped**.
- KuyumSmartTest may be written (it is the test DB). PROD is read-only for this work; its migration goes through
  `Manage-KuyumSmart.ps1` choice 4, by the user.
- Values: choice and catalogue values are whitespace-normalised (runs of whitespace → one space, trimmed). Column
  sizes: `Value` and `Option` nvarchar(200) (`TrackedOrderLine.AttributeMaxLength`). `Option` compares exactly
  (`Latin1_General_100_BIN2`, as `VariantFieldMapping.VariantTypeName`); `Value` keeps the database's Turkish
  case-insensitive collation.
- No compatibility shims for the old contract (`figures`, `chainType` … on the DTO/request): nothing outside this
  branch uses them.
- New backend message keys go into all three `AppTranslations.{tr,en,de}.json`.
- Comments and doc comments read like the surrounding code: plain sentences about the tenant, no "·" separators.

## Review Focus

1. **The sync saves a new web order with no tenant session** — every piece and choice row must carry the order's
   `TenantId`. Pinned in Task 2 (`ASyncMadeOrder_CarriesItsTenantToEveryRow`).
2. **The sync re-reads an unchanged order** — nothing written, no `order-changed`. Pinned in Task 3
   (`AnUnchangedReRead_WritesNothing`).
3. **A "Güncellendi" web order edited in the form** keeps its unmapped ikas options and a choice whose value the web
   tenant no longer sells. Pinned in Task 3 (`AnEdit_KeepsTheHeldIgnoredOptions_AndARetiredValue`).
4. **A filter value from the address with other spacing or case** (`?size=60%20%20cm`, `?figure=kalp`) finds the same
   pieces. Pinned in Task 4 (`AFilterValue_IsMatchedWhateverItsSpacingAndCase`).
5. **A joined text with more parts than the product has options** (3 parts, 2 options) is converted without losing a
   part (the extra part gets `Option` null) and the guard still balances. Pinned in Task 2
   (`ExtraParts_KeepTheirValue_WithNoOption`).

---

### Task 1: Undo the JSON attempt, then the domain model

**Files:**
- Delete (via `migrations remove`): `src/backend/Infrastructure/Data/Migrations/20261028201032_SplitLineFigures.cs`,
  `.Designer.cs`, `src/backend/Tests/OrderTracking/SplitLineFiguresMigrationTests.cs`
- Create: `src/backend/Domain/OrderTracking/TrackedOrderLineChoice.cs`
- Modify: `src/backend/Domain/OrderTracking/TrackedOrderLine.cs`, `TrackedOrder.cs` (`Parts`),
  `OrderText.cs`, `OrderCatalogProduct.cs` (`TakeChannel`)
- Test: `src/backend/Tests/OrderTracking/TrackedOrderTests.cs`, new `OrderTextTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record LineChoice(LineField Field, string? Option, string Value);` (in `TrackedOrderLine.cs`,
    replaces `LineOption`)
  - `public sealed record LineAttributes(string? Personalization = null, IReadOnlyList<LineChoice>? Choices = null);`
  - `OrderLineDraft(int? CatalogProductId, string? ExternalProductId, string ProductName, string? ImageId, int Quantity,
    decimal UnitPrice, LineAttributes Attributes, bool FontByImage = false, string? ExternalLineId = null)` — the
    `ExtraOptions` parameter goes (they are `Field = LineField.Ignored` choices).
  - `TrackedOrderLineChoice : BaseEntity<int>, ITenantEntity` — `int TenantId { get; set; }`,
    `int TrackedOrderLineId { get; init; }`, `LineField Field { get; private set; }`, `string? Option { get; private set; }`,
    `string Value { get; private set; }`, `int Position { get; private set; }`; `internal static TrackedOrderLineChoice
    Of(LineChoice choice, int position)`; `internal void MoveTo(int position)`; `public void FileUnder(LineField field)`.
  - `TrackedOrderLine`: `int TenantId { get; set; }` (implements `ITenantEntity`),
    `List<TrackedOrderLineChoice> Choices { get; private set; }`, `IEnumerable<string> ValuesOf(LineField field)`
    (in `Position` order). Removed: `Figure`/`Figures`, `ChainType`, `Size`, `Plating`, `StoneStyle`,
    `DesignTemplate`, `ExtraOptions`.
  - `public static class OrderText` (was `internal`): adds `public static string? Choice(string? value, int maxLength)`.

- [ ] **Step 1: Revert the JSON migration on KuyumSmartTest and remove it**

```bash
dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt
export ArtifactsPath="$PWD/src/backend/Tests/bin/alt" UseArtifactsOutput=true ASPNETCORE_ENVIRONMENT=Development
dotnet ef database update 20261026173500_OrderDuplicateIndexes --project src/backend/Infrastructure --startup-project src/backend/Api --no-build
dotnet ef migrations remove --project src/backend/Infrastructure --startup-project src/backend/Api --no-build
```
Expected: "Reverting migration '20261028201032_SplitLineFigures'", the files gone, the snapshot back to
`Figure` text. Then a read-only check on KuyumSmartTest: `COL_LENGTH('TrackedOrderLines','Figure')` = 400 and
`SELECT COUNT(*) FROM TrackedOrderLines WHERE Figure LIKE N'%, %'` = 13. Delete
`SplitLineFiguresMigrationTests.cs`.

- [ ] **Step 2: Write the failing domain tests**

In `OrderTextTests.cs`:
```csharp
[Theory]
[InlineData("BÜYÜK  KALP", "BÜYÜK KALP")]
[InlineData("  60\tcm \n", "60 cm")]
[InlineData("   ", null)]
public void AChoice_IsOneSpellingOfItsWords(string typed, string? stored) =>
    Assert.Equal(stored, OrderText.Choice(typed, 200));
```
In `TrackedOrderTests.cs`:
- `ALine_HoldsEachChoiceAsARow`: a draft with choices `(Figure,"1. CHARM","NAZAR")`, `(Figure,"2. CHARM","KALP")`,
  `(Size,"Zincir Uzunluğu","60  cm")` → `line.Choices` has 3 rows, positions 0,1,2, the size stored `"60 cm"`;
  `line.ValuesOf(LineField.Figure)` = `["NAZAR","KALP"]`.
- `ApplyingTheSameChoices_ChangesNoRow`: apply the same draft again → the same three `TrackedOrderLineChoice`
  instances (`Assert.Same`) in `line.Choices`, positions unchanged.
- `ApplyingOtherChoices_KeepsWhatStays_AndReplacesTheRest`: second draft drops "2. CHARM", adds
  `(ChainType,"Zincir Çeşidi","Forse")` and puts the size first → the NAZAR and size rows are the same instances,
  KALP gone, Forse added, positions follow the new draft.
- `ABlankChoice_IsNoRow`: a choice with value `"  "` adds nothing.

- [ ] **Step 3: Run them to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~OrderTextTests|FullyQualifiedName~TrackedOrderTests"`
Expected: compile errors (`LineChoice`, `OrderText.Choice` not defined).

- [ ] **Step 4: Implement the domain**

- `OrderText.Choice`: collapse every run of `char.IsWhiteSpace` to one space, trim, blank → null, then `Fit`.
- `TrackedOrderLine.Apply`: personalization as today; choices diffed by `(Field, Option, Value)` (ordinal) against
  the normalised, non-blank wanted list: a held match stays and `MoveTo` its new position; unmatched held rows are
  removed from `Choices`; unmatched wanted ones are added with `TrackedOrderLineChoice.Of`. `DraftOf` copies every
  choice (Ignored ones included) in `Position` order.
- `TrackedOrder.Parts` ("Pieces"): replace the six columns and `ExtraOptions` with
  `string.Join(',', l.Choices.OrderBy(c => c.Field).ThenBy(c => c.Option, StringComparer.Ordinal).ThenBy(c => c.Value, StringComparer.Ordinal).Select(c => $"{(int)c.Field}:{c.Option}={c.Value}"))`.
- `OrderCatalogProduct.TakeChannel`: each variant's values through `OrderText.Choice`, blanks dropped.
- Fix every other compile error in `Domain` (the constructor of `LineAttributes` moved).

- [ ] **Step 5: Run the domain tests to verify they pass**

Same command as Step 3. Expected: PASS. (The rest of the solution does not compile yet; that is Task 2–4.)

---

### Task 2: Persistence — keys, the choice table, the migration

**Files:**
- Create: `src/backend/Infrastructure/Data/Configurations/TrackedOrderLineChoiceConfiguration.cs`, the migration
  `src/backend/Infrastructure/Data/Migrations/<timestamp>_LineChoices.cs` (+ Designer), test
  `src/backend/Tests/OrderTracking/LineChoicesMigrationTests.cs`, `src/backend/Tests/OrderTracking/LineChoiceTenancyTests.cs`
- Modify: `TrackedOrderConfiguration.cs` (line 47), `TrackedOrderLineConfiguration.cs`,
  `src/backend/Application/Common/Interfaces/IApplicationDbContext.cs`, `ApplicationDbContext.cs`

**Interfaces:**
- Consumes: Task 1's entities.
- Produces: `DbSet<TrackedOrderLineChoice> TrackedOrderLineChoices` on `IApplicationDbContext`; migration class
  `LineChoices` with `internal static string FillLineTenantSql(string lines, string orders)`,
  `internal static string FillChoicesSql(string lines, string products, string mappings, string choices)`,
  `internal static string GuardSql(string lines, string products, string mappings, string choices)` and
  `internal static string RestoreColumnsSql(string lines, string choices)` (Down).

- [ ] **Step 1: Configure the keys and the table**

- `TrackedOrders`: `HasAlternateKey(o => new { o.TenantId, o.Id })`.
- Order → lines: `HasMany(o => o.Lines).WithOne().HasForeignKey(l => new { l.TenantId, l.TrackedOrderId }).HasPrincipalKey(o => new { o.TenantId, o.Id }).OnDelete(Cascade)`.
- `TrackedOrderLines`: `HasAlternateKey(l => new { l.TenantId, l.Id })`; drop the six column mappings and the
  `ExtraOptions`/`Figures` complex collections; `HasMany(l => l.Choices).WithOne().HasForeignKey(c => new { c.TenantId, c.TrackedOrderLineId }).HasPrincipalKey(l => new { l.TenantId, l.Id }).OnDelete(Cascade)`.
  Keep `IX_TrackedOrderLines_TrackedOrderId` (with `ProductName` included) for now; Task 6 decides.
- `TrackedOrderLineChoices`: `Option` max 200, collation `Latin1_General_100_BIN2`; `Value` max 200, required;
  index `(Field, Value, TenantId)` including `TrackedOrderLineId`, named `IX_TrackedOrderLineChoices_Field_Value_TenantId`.
- Remember `ApplicationDbContext` adds a `TenantId` index per tenant entity on its own — do not add another.

- [ ] **Step 2: Write the failing tenancy tests** (`LineChoiceTenancyTests`, `[RequiresDockerFact]`, `SqlServerFixture`)

- `ASyncMadeOrder_CarriesItsTenantToEveryRow`: with a SuperAdmin context (`FakeCurrentUser.SuperAdmin()`, as the sync
  job), `TrackedOrder.Import(...)` of a piece with two choices, `row.TenantId = tenant`, `Add`, `SaveChanges`; read back
  with `IgnoreQueryFilters()` → the order's, the piece's and both choices' `TenantId` equal `tenant`.
- `ATypedOrder_CarriesItsTenantToEveryRow`: the same through a tenant user's context with `TenantId` left 0.
- `ARowOfAnotherTenant_IsRefusedByTheDatabase`: raw `INSERT INTO TrackedOrderLineChoices` with a `TenantId` other than
  its piece's → `SqlException` (FK violation).

- [ ] **Step 3: Write the failing migration data tests** (`LineChoicesMigrationTests`, temp tables of the old shape,
  pattern of `OrderMarkMigrationTests`)

Old shape: `#l (Id, TenantId, CatalogProductId, Figure, ChainType, Size, Plating, StoneStyle, DesignTemplate,
ExtraOptions)`, `#p (Id, TenantId, Variants)`, `#m (TenantId, VariantTypeName, Field)`, `#c` the new choices shape.
- `EveryColumn_BecomesRows_UnderItsOption`: a necklace with `Figure "NAZAR, KALP"` (product with "1. CHARM",
  "2. CHARM"), `ChainType "Forse"` (option "Zincir Çeşidi"), `Size "60  cm"`, `ExtraOptions [{"Name":"Hediye paketi","Value":"Kutulu"}]`
  → rows `(2,"1. CHARM","NAZAR",0) (2,"2. CHARM","KALP",1) (3,"Zincir Çeşidi","Forse",2) (4,"Zincir Uzunluğu","60 cm",3) (8,"Hediye paketi","Kutulu",4)`.
- `AValueNoOptionHolds_KeepsItWithNoOption`: `Plating "GOLD"` on a product with no plating option → `(5,null,"GOLD")`.
- `ExtraParts_KeepTheirValue_WithNoOption`: `Figure "A, B, C"` on a two-option product → A and B under their options,
  C with `Option` null; `GuardSql` raises nothing.
- `TheGuard_StopsTheDrop_WhenARowIsMissing`: delete one `#c` row, run `GuardSql` → `SqlException`.
- `TheWayBack_RebuildsTheColumns`: `RestoreColumnsSql` on the rows above → `Figure "NAZAR, KALP"`, `Size "60 cm"`,
  `ExtraOptions` JSON with the gift option, others null.

- [ ] **Step 4: Run them to verify they fail**

Run: `dotnet test … --filter "FullyQualifiedName~LineChoicesMigrationTests|FullyQualifiedName~LineChoiceTenancyTests"`
Expected: compile errors (`LineChoices` not defined).

- [ ] **Step 5: Scaffold and write the migration**

`dotnet ef migrations add LineChoices --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations --no-build`
(after building to alt). Then reorder `Up`: add `TrackedOrderLines.TenantId` (default 0) → `EXEC(FillLineTenantSql)` →
alternate keys and composite FKs → create `TrackedOrderLineChoices` → `EXEC(FillChoicesSql)` → `EXEC(GuardSql)` →
drop the old FK/index on `TrackedOrderId` that the composite replaces, then the seven old columns. Every data step
is `migrationBuilder.Sql($"EXEC(N'{X.Replace("'", "''")}')")`. `Down` mirrors it with `RestoreColumnsSql`.

`FillChoicesSql` rules (spec §11): unpivot the six columns with their `LineField` (Figure 2, ChainType 3, Size 4,
Plating 5, StoneStyle 6, DesignTemplate 7) and `ExtraOptions` (`OPENJSON`, Field 8, `Option` = its `Name`); the
product's options per field come from `OPENJSON(Variants)` joined to the mappings with `COLLATE Latin1_General_100_BIN2`
and ranked by their position; a column whose product files ≥2 options under it is split on `N', '` (part *i* → the
*i*-th option, a part past the last option → null); a single value takes the option whose normalised values hold it,
else null; values normalised with the `NCHAR(1)/NCHAR(2)` collapse trick
(`REPLACE(REPLACE(REPLACE(LTRIM(RTRIM(x)), N' ', N' '+NCHAR(1)), NCHAR(1)+N' ', N''), NCHAR(1), N'')` after mapping
tabs and new lines to spaces); blanks skipped; `Position` = `ROW_NUMBER()` per line over (field order, part order,
extras' array order) − 1; `TenantId` from the line. `GuardSql` counts the same non-blank parts and `THROW 50000` when
they differ from the rows written.

- [ ] **Step 6: Run the new tests to verify they pass**, then apply the migration to KuyumSmartTest

Same filter as Step 4 → PASS. Then `dotnet ef migrations has-pending-model-changes` → "No changes", and
`dotnet ef database update` (to KuyumSmartTest) → "Applying migration '…_LineChoices'". Read-only check: rows in
`TrackedOrderLineChoices` with `Field = 2` and `Option LIKE N'_. CHARM'` = 26; `COL_LENGTH('TrackedOrderLines','Figure')`
is null; no line with `TenantId = 0`.

---

### Task 3: The write side — translator, request, checks, the mapping change

**Files:**
- Modify: `Application/OrderTracking/Common/IkasOrderTranslator.cs`, `TrackedOrderForm.cs`,
  `TrackedOrderLineDrafts.cs`, `Setup/SetVariantMapping/SetVariantMappingCommand.cs`, the three
  `Api/Resources/Localization/AppTranslations.*.json`
- Test: `Tests/OrderTracking/IkasOrderTranslatorTests.cs`, `OrderTrackingSyncTests.cs`,
  `TrackedOrderFormValidationTests.cs`, every test that builds `LineAttributes`/`TrackedOrderLineRequest`

**Interfaces:**
- Consumes: Task 1 domain; Task 2 `TrackedOrderLineChoices`.
- Produces:
  - `public sealed record TrackedOrderLineChoiceRequest(LineField Field, string? Option, string? Value);`
  - `TrackedOrderLineRequest(int? Id, int? CatalogProductId, int Quantity, decimal UnitPrice, string? Personalization,
    IReadOnlyList<TrackedOrderLineChoiceRequest>? Choices, bool FontByImage)`
  - `TrackedOrderLineDrafts.OptionsOf(OrderCatalogProduct product, IReadOnlyDictionary<string, LineField> fields, LineField field) : IReadOnlyList<CatalogVariant>`;
    `Offered(...)` keeps its signature and returns normalised values.
  - Error key `Lines[{i}].Choices[{j}].Value`; message keys `Validation.OrderTracking.Value.NotOffered` (`{0}` = that
    option's values), `Validation.OrderTracking.Plating.NotListed`, `Validation.OrderTracking.Value.NotSold`,
    `Validation.OrderTracking.Choice.OnePerOption` (replaces `Figure.OnePerOption`: tr "Her seçenek için bir değer
    seçilir.", en "One value is picked for each option.", de "Pro Option wird ein Wert gewählt.").

- [ ] **Step 1: Write the failing tests**

- Translator `TwoCharms_AreTwoChoices_NothingJoined`: values `1. CHARM NAZAR`, `2. CHARM KALP`, `Zincir Çeşidi Forse`,
  unmapped `Hediye paketi Kutulu` → `Attributes.Choices` = `[(Figure,"1. CHARM","NAZAR"), (Figure,"2. CHARM","KALP"),
  (ChainType,"Zincir Çeşidi","Forse"), (Ignored,"Hediye paketi","Kutulu")]` in that order. Update the other
  translator tests to read `Choices`.
- Sync `AnUnchangedReRead_WritesNothing`: sync a web order twice with the same ikas data; before the second
  `SaveChanges` the context's `ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged)` is empty — run
  it through the real `OrderTrackingSync` with an `IOrderChangeBus` fake and assert nothing was published the
  second time.
- Sync `AnEdit_KeepsTheHeldIgnoredOptions_AndARetiredValue`: a web order with a "Hediye paketi" option and size
  "50 cm"; the catalogue drops "50 cm"; an `UpdateTrackedOrderCommand` sending the same size and no Ignored choice →
  success, the piece still holds both.
- Sync (rewrite the JSON-era tests): `TwoCharms_AreTakenEachFromItsOwnList` (keys `Lines[0].Choices[1].Value` for
  the wrong second charm, `Choices[1]` for a second "1. CHARM"), `AValueForAColumnTheProductHasNoOptionIn_IsRefused`
  (`Lines[0].Choices[0].Value`), `ABlankChoice_IsNoChoice`.
- Sync `AMappingChange_MovesEveryStoredChoiceOfTheOption`: a marked web order and a typed order whose pieces hold a
  "Bilezik Ölçüsü" choice as `Ignored`; `SetVariantMappingCommand` files it under `Size` → both rows read `Size`, and
  the size filter (Task 4) finds both orders. Filing it back under `Ignored` moves them back.
- Validator: a request choice with `Field = Personalization` or `Ignored` → error on `Lines[0].Choices[0].Field`;
  `Value`/`Option` longer than 200 → error.

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test … --filter "FullyQualifiedName~KuyumSmart.Tests.OrderTracking"` → compile errors, then failures.

- [ ] **Step 3: Implement**

- Translator: every variant value becomes `new LineChoice(field, typeName, value)` (Ignored when unmapped), in ikas's
  order; text options still joined into `Personalization` with a space.
- `TrackedOrderLineDrafts.BuildAsync`: per request choice `j`, skip blank values; a choice the held line has
  (same field, option, normalised value) passes; otherwise the rules of spec §7. Ignored choices are not taken from the
  request: the held line's Ignored choices are appended (as `ExtraOptions` were). An uncatalogued held line keeps its
  choices as sent.
- `SetVariantMappingCommand`: inside `BeginTransactionAsync`, `context.TrackedOrderLineChoices.Where(c => c.Option == mapping.VariantTypeName).ExecuteUpdateAsync(s => s.SetProperty(c => c.Field, request.Field))`,
  then the existing `MapTo` + `RereadOrders` + `SaveChangesAsync`, commit, `sync.RunNow`.
- In the three `AppTranslations.*.json`: add `Validation.OrderTracking.Choice.OnePerOption`, remove
  `Validation.OrderTracking.Figure.OnePerOption`.
- Make every other test that built the old attributes compile (named `Size:`/`ChainType:` → `Choices:`).

- [ ] **Step 4: Run to verify they pass**

Same filter → PASS, 0 skipped.

---

### Task 4: The read side — DTO, read model, Excel, report, filters, filter choices

**Files:**
- Modify: `Application/OrderTracking/Common/OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`,
  `TrackedOrderFilter.cs`, `Orders/ExportTrackedOrders/ExportTrackedOrdersQuery.cs`,
  `Reports/ReportInput.cs`, `Reports/OrderTrackingReportBuilder.cs`,
  `Reports/GetOrderTrackingReport/GetOrderTrackingReportQuery.cs`,
  `Catalog/GetOrderLineChoices/GetOrderLineChoicesQuery.cs`
- Test: `Tests/OrderTracking/TrackedOrderListFilterTests.cs`, `OrderTrackingSyncTests.cs`
  (`TheFilterChoices_AreTheWebShopsValues`), `GetOrderTrackingReportTests.cs`, `OrderTrackingReportBuilderTests.cs`

**Interfaces:**
- Consumes: Tasks 1–3.
- Produces: `TrackedOrderLineDto(..., string? Personalization, IReadOnlyList<LineChoice> Choices, bool FontByImage, ...)`
  — `Figures`, the five attribute fields and `ExtraOptions` removed, `Choices` in `Position` order;
  `ReportLine(..., IReadOnlyList<string> Platings, ...)` replacing `string? Plating`.

- [ ] **Step 1: Write the failing tests**

- Filter `AChainASizeAndAFigure_AreThePiecesOwn` (rewrite the JSON-era one with `Choices`), same expectations.
- Filter `AFilterValue_IsMatchedWhateverItsSpacingAndCase`: `Size = "60  cm"` and `Figure = "kalp"` find the pieces
  holding `60 cm` and `KALP`.
- Filter choices `TheFilterChoices_AreOneSpellingEach`: products holding `BÜYÜK  KALP` (1. CHARM), `BÜYÜK KALP`
  (2. CHARM) and `Kalp` / `KALP` → `Figures` holds one `BÜYÜK KALP` and one of `Kalp`/`KALP` (the first met).
- Report: a piece with no plating counts under the "not written" row; a piece with two plating choices counts under
  both.

- [ ] **Step 2: Run them to verify they fail** — same filter as Task 3, Step 2.

- [ ] **Step 3: Implement**

- Filter: `chainType`/`size`/`figure` through `OrderText.Choice(..., 200)`; piece expression
  `l.Choices.Any(c => c.Field == LineField.Size && c.Value == size)` and alike.
- Filter choices: values through `OrderText.Choice`, `DistinctBy(v => v, StringComparer.Create(tr-TR, ignoreCase: true))`,
  then the existing `LeadingNumber` / tr-TR order.
- Excel: one column per field as today, `string.Join(", ", values of that field in Position order)`, null when none.
- Report: project `Platings`; `Share(pieces, p => p.Line.Platings.Count == 0 ? [null] : p.Line.Platings)`.

- [ ] **Step 4: Run to verify they pass**, then the whole backend suite

`dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt` → 0 failed, 0 skipped.

---

### Task 5: The client and the screens

**Files:**
- Regenerate: `src/angular/src/app/core/api/` (Orval from a 5123 instance of the working tree; restore unchanged
  files' bytes — Orval rewrites line endings)
- Modify: `features/order-tracking/order-labels.ts`, `order-entry/order-entry.ts`, `order-entry/order-entry.html`,
  `order-entry/web-edit.ts`, `order-list/order-list.ts`
- Test: `order-labels.spec.ts`, `order-entry/order-entry.spec.ts`, `order-entry/web-edit.spec.ts`,
  `order-detail/order-compare.spec.ts`, `order-detail/order-compare-dialog.spec.ts`

**Interfaces:**
- Consumes: Task 3–4 contract (`choices: LineChoice[]` on the DTO, `TrackedOrderLineChoiceRequest[]` on the request).
- Produces (in `order-labels.ts`):
  - `export interface ChoiceSlot { field: ChoiceField; option: string | null; value: string | null; }`
  - `export function choiceSlots(variants: readonly CatalogVariant[], mappings: readonly VariantMappingDto[], held: readonly ChoiceSlot[]): ChoiceSlot[]`
    — one slot per option the product files under each `CHOICE_FIELDS` column, in that order; a Plating slot with
    `option: null` when the product has no plating option; each slot holds the held value of the same field and
    option; held slots with no matching slot appended (kept).
  - `setAttributes(line)` built from `line.choices`: a column with one choice → `{ field, value }`, with more →
    `{ name: option, value }` each, then the Ignored ones as `{ name: option, value }`.
  - `figureOptions` removed (folded into `choiceSlots`).

- [ ] **Step 1: Regenerate the client** — start the alt build on 5123 (Development, KuyumSmartTest is already
  migrated), `orval.alt.config.ts` pointing at 5123, regenerate, restore byte-identical files, delete the alt config,
  stop 5123 by PID. Expected delta: `trackedOrderLineDto.ts`, `trackedOrderLineRequest.ts`, new
  `trackedOrderLineChoiceRequest.ts`, `lineChoice.ts`, `lineOption.ts` removed, `models/index.ts`.

- [ ] **Step 2: Write the failing specs**

- `order-labels.spec.ts`: `choiceSlots` for the charm necklace (two Figure slots then a ChainType slot then a
  Plating `null` slot); a held retired value kept as an appended slot; `setAttributes` naming two charms by option and
  one size by field, Ignored last.
- `order-entry.spec.ts`: the two-charm edit test reads `choices`; saving sends one request choice per slot, blank ones
  with `value: null`, in slot order.
- `web-edit.spec.ts`: the same choices in another order is no change; a changed charm is a change.

- [ ] **Step 3: Implement**

- `order-entry.ts`: `LineDraft.choices: ChoiceSlot[]` replaces `figures`, `chainType`, `size`, `plating`,
  `stoneStyle`, `designTemplate`; `lineFor` builds slots with `choiceSlots(..., [])` and sets the GOLD default on the
  Plating slot (`defaultPlating`); the existing-products effect re-lays held choices with `choiceSlots`;
  `order()` maps slots to `{ field, option, value }`; `uncataloguedValues` reads slot values.
- `order-entry.html`: one `p-select` per slot (`[formField]="line.choices[c].value"`), its options the slot option's
  values, or the tenant's plating list for the Plating `null` slot; label = the column's
  `orderTracking.lineField.*` when the column has one slot, else the option's name; an `<app-field-error>` per slot.
- `web-edit.ts`: compare choices sorted by field, option, value.
- `order-list.ts` `attributesOf`: values of Figure, Size, ChainType, Plating, StoneStyle in that column order.

- [ ] **Step 4: Run to verify**

`rm -rf node_modules/.vitest-cache && npx ng test --watch=false --include="src/app/features/order-tracking/**/*.spec.ts"` → all pass;
`npm run lint` → clean; `npx ng build --output-path <scratchpad>/ngbuild` → bundle generated (never `npm run build`:
it writes `wwwroot` under the user's running backend).

---

### Task 6: Measure, decide the line index, write it down

**Files:**
- Modify (only if the measurement says so): `TrackedOrderLineConfiguration.cs` + a migration `LineIndexes`
- Modify: `docs/order-tracking/ORDER-TRACKING.md`

- [ ] **Step 1: Fill a throwaway database** — a Docker SQL Server 2022 container on a spare port, the migrations
  applied by the alt build started against it (`ConnectionStrings__TestConnection` env var), then a script inserting
  10 tenants × 10,000 orders × ~1.1 pieces × ~3 choices with realistic values (sizes 40–70 cm, ring sizes, two chain
  types, 25 figures).

- [ ] **Step 2: Read the plans** — `SET STATISTICS IO ON; SET STATISTICS PROFILE ON;` for: the list's count + first
  page with `Size = '60 cm'` for one tenant, the same with `Figure`, and the duplicate rule's query
  (`OrderDuplicates.FlaggedIdsAsync`'s SQL, taken from the EF log). Record the logical reads with the tenant predicate
  as EF writes it (`@p = 1 OR TenantId = @t`) and as #261 would (`TenantId = @t`).

Expected: the choice filter seeks `IX_TrackedOrderLineChoices_Field_Value_TenantId` in both forms (reads proportional
to all tenants' matches before #261, to one tenant's after). If the duplicate rule regressed against
`IX_TrackedOrderLines_TrackedOrderId`, keep that index; if the composite FK's index serves it equally with
`ProductName` included, fold them (migration `LineIndexes`).

- [ ] **Step 3: Update `ORDER-TRACKING.md`** — replace the figure-per-type paragraph (under "How the parts fit") with
  the choice-row rule; the piece-filter paragraph's "no index on purpose" sentence with the index and the recorded
  reads; the trap "a field it has none for takes nothing" stays; add: a mapping change moves every stored choice of
  that option (`SetVariantMappingCommand`); the tenant number on pieces and choices is enforced by composite keys.
  Remove the Docker container.

---

### Task 7: End-to-end verification

- [ ] **Step 1: Whole suites** — backend `dotnet test` (0 failed, 0 skipped), frontend specs, lint, build.

- [ ] **Step 2: PROD dry run, read-only** — run `FillChoicesSql`'s SELECT part (no INSERT) and `GuardSql`'s counts
  against PROD inside `BEGIN TRAN … ROLLBACK` on copies in `#temp` tables (`SELECT … INTO #l FROM TrackedOrderLines`),
  report the counts per field and any row with `Option` null.

- [ ] **Step 3: Browser check at 375×667** against the alt build served from 5123 (`ASPNETCORE_WEBROOT` = the
  scratch ngbuild, `ASPNETCORE_STATICWEBASSETS` = a missing file), SuperAdmin impersonating Eli Star's owner, one
  login: the list's three filters (`?figure=NAZAR`, `?size=60%20cm`) count and draw; #47's form shows two charm lists
  holding BÜYÜK KALP and TAÇ; a typed order of the charm necklace with two charms saved, read back, then cancelled;
  no sideways scroll; no console error. Exit impersonation, stop 5123 by PID.

- [ ] **Step 4: Report** — every file changed, the test counts, the measured reads, and what the user owes (PROD
  migration via `Manage-KuyumSmart.ps1` choice 4, a 5122 restart).
