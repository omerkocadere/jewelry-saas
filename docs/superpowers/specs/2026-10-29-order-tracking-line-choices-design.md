# Sipariş Takip — a piece's choices as rows, and the piece filters

Date: 2026-10-29 · Branch: `feat/order-tracking` · Asked by the user (Ünal Bey's tenant, Eli Star, tenant 6).

## Why

The order list must filter by **Zincir çeşidi**, **Boy / ölçü** and **Figür** — "the Aile Kolyesi orders in 60 cm".
Today a piece holds its choices in six text columns (`Figure`, `ChainType`, `Size`, `Plating`, `StoneStyle`,
`DesignTemplate`) and one JSON list of the ikas options no column takes (`ExtraOptions`). Two things break on that:

- **A product with two options filed under one column joins them into one text.** "Çok Charmlı Eş Kolyesi" is sold
  with a "1. CHARM" and a "2. CHARM", both filed under Figür, so 13 web pieces hold `NAZAR, KALP` — a value no list
  offers, no filter finds, and the form cannot show.
- **Nothing a filter starts from can be indexed per tenant.** SQL Server here is 2022 (16.0, compatibility 160,
  Standard): a value inside a JSON array cannot be indexed (JSON indexes are SQL Server 2025), and
  `TrackedOrderLines` has no `TenantId`, so any index on it holds every tenant's pieces.

An earlier, uncommitted attempt on this branch moved the figures into a JSON column (`TrackedOrderLine.Figures`,
migration `20261028201032_SplitLineFigures`, applied to KuyumSmartTest only, never to PROD). This design replaces it.

## Goals

1. Filter the order list by chain type, size and figure, each on the same piece as the list's other piece filters
   (kind, group, stock-or-drawing, product, stage).
2. A piece holds any number of values for a column — two charms are two figures — and never a joined text.
3. The filters stay fast as tenants and pieces grow: the filter reads only the asked tenant's matching rows once issue
   #261 (the tenant filter's `(@p = 1 OR TenantId = @t)` blocks index seeks) is fixed, and an index still serves it
   before that.
4. No data is lost or silently hidden, and no value is stored that the screen and the server would not accept.

## Non-goals

- Fixing #261 itself (a separate issue for all 59 tenant tables).
- `TenantId` on the project's other child tables (fiş items, transfer items, order events, calls …): they are always
  read through their parent, which is a valid pattern; they are not touched.
- The personalization text: it stays one free-text column on the piece (the search key is built from it). ikas text
  boxes keep being joined into it.
- Row-level security.

## Anti-goals — a failure even if it works

- A piece's choices vanish from the screen because a row got the wrong tenant number.
- The sync's re-read of an unchanged order writes rows, or publishes `order-changed`, as if it had changed.
- The filter list shows two entries that look identical on screen (`BÜYÜK  KALP` and `BÜYÜK KALP`).
- A migration that drops a column before every value in it has a row.

## Decisions

The user decided: the three filters; no broken data in the database; the two charms kept apart; and that the design
is the architect's call, judged by best practice rather than this project's habits. Everything below is that call.

### 1. One row per chosen value: `TrackedOrderLineChoice`

New entity, table `TrackedOrderLineChoices`, a child of `TrackedOrderLine` (cascade delete):

| Column | Type | Meaning |
|---|---|---|
| `Id` | int, identity | |
| `TenantId` | int | the tenant — see 2 |
| `TrackedOrderLineId` | int | the piece |
| `Field` | `LineField` (int) | the panel column: Figure, ChainType, Size, Plating, StoneStyle, DesignTemplate, or Ignored for an ikas option no column takes |
| `Option` | nvarchar(200), null | the ikas option it was picked under ("1. CHARM", "Zincir Uzunluğu"); null for a plating from the tenant's own list and for a value no option of the product holds (an import) |
| `Value` | nvarchar(200) | the value, whitespace-normalised (see 4) |
| `Position` | int | the order on the piece: ikas's order for a web piece, the form's for a typed one |

The piece loses `Figures` (the JSON attempt), `ChainType`, `Size`, `Plating`, `StoneStyle`, `DesignTemplate` and
`ExtraOptions`. It keeps `Personalization`, `FontByImage`, `SearchKey`.

Example, web order #47's necklace:

| Field | Option | Value |
|---|---|---|
| Figure | 1. CHARM | BÜYÜK KALP |
| Figure | 2. CHARM | TAÇ |
| ChainType | Zincir Çeşidi | Singapur ( KALIN ) Zincir |

**Why a table:** SQL Server 2022 indexes no value inside a JSON array; rows match a relational query's speed (Microsoft
Learn, *Store JSON documents*). **Why one table for every column, not only figures:** the joined-text defect is a
property of every single-text column the tenant's mappings can feed twice; one shape removes it everywhere, and one
index serves every present and future piece filter. `Field` is stored, not looked up through `VariantFieldMappings`,
because a tenant-list plating has no option and because the filter must seek on it. A stored `Field` must follow the
owner's mapping, which the re-read alone does not do (a marked web order goes through `TakeOverMark`, which never
touches its pieces, and a typed order is never re-read) — see 12.

### 2. The tenant number on the piece and the choice, enforced by the database

- `TrackedOrderLines` gets `TenantId` (implements `ITenantEntity`).
- Alternate keys: `TrackedOrders (TenantId, Id)` and `TrackedOrderLines (TenantId, Id)`.
- Foreign keys become composite: `TrackedOrderLines (TenantId, TrackedOrderId) → TrackedOrders (TenantId, Id)` and
  `TrackedOrderLineChoices (TenantId, TrackedOrderLineId) → TrackedOrderLines (TenantId, Id)`.
- `TrackedOrderLineChoice` implements `ITenantEntity`.

**Why:** Microsoft's multitenant guidance stores the tenant id in every table holding tenant-owned data; the choice
table is the one the filter starts from, so it needs the id for its index. A denormalised id is only safe when it
cannot drift: with the composite keys a row carrying another tenant's number — or 0, which the sync would write if it
forgot, since it runs with no tenant session and `TenantEntityInterceptor` stamps nothing then — is refused by the
database instead of being hidden by the tenant filter. The piece needs the id because it is the middle link of that
chain.

**How the value gets there:** EF propagates principal key values into a dependent's foreign key, so setting
`TrackedOrder.TenantId` (the sync does, `OrderTrackingSync` sets `row.TenantId`; the interceptor does for a typed
order) fills the pieces' and the choices' id. This is to be **proved by tests, not assumed**: a sync-made order and a
typed order each saved, their rows read back with `IgnoreQueryFilters`, every id equal to the order's.

### 3. Indexes

- `TrackedOrderLineChoices (Field, Value, TenantId) INCLUDE (TrackedOrderLineId)` — the filter's. With #261 open the
  seek runs on `Field` and `Value` and the tenant is checked inside the index; once #261 is fixed it seeks on all three.
- `TrackedOrderLineChoices (TenantId, TrackedOrderLineId)` — the composite FK's, and loading a piece's choices.
- `TrackedOrderLines`: the composite FK needs `(TenantId, TrackedOrderId)`. `IX_TrackedOrderLines_TrackedOrderId`
  (with `ProductName` included) serves the duplicate rule (`OrderDuplicates`); the builder either keeps it or folds it
  into the FK's index with the same include, choosing by the duplicate query's plan read before and after.

The builder reads the actual plans (`SET STATISTICS IO, PROFILE`) for the chain/size/figure filter and the duplicate
rule, on a throwaway Docker database filled to several tenants and ~100k pieces, and records the logical reads.

### 4. One spelling of a value

- A choice value and a catalogue variant value are stored with whitespace runs collapsed to one space and trimmed —
  one normaliser in the existing `Domain/OrderTracking/OrderText.cs`, made reachable from Application (the class is
  `internal` and Domain has no `InternalsVisibleTo`), used by `OrderCatalogProduct.TakeChannel`, by the choice
  itself, by the check in `TrackedOrderLineDrafts`, by `GetOrderLineChoicesQuery` and on the incoming filter value. ikas's
  `BÜYÜK  KALP` and `BÜYÜK KALP` become one value, and the "must be one of the product's values" check compares the
  same spelling on both sides.
- Case is left as written. The `Value` column keeps the database's Turkish case-insensitive collation, so a filter for
  `KALP` finds `Kalp`; the filter-choice list is deduplicated case-insensitively (tr-TR), keeping the first spelling.

### 5. Writes are diffed

`TrackedOrderLine.Apply` (called by the sync's refile, the form's edit and the import) compares the wanted choices
with the held ones by `(Field, Option, Value)`: a held one that is wanted stays untouched (its `Position` updated only
if it moved), a held one no longer wanted is removed, a wanted one not held is added. Re-reading an unchanged web
order therefore writes nothing and publishes no `order-changed` (`OrderChangeInterceptor`) — a test pins it.

### 6. The contract

- Domain: `LineAttributes` is replaced by the personalization plus `IReadOnlyList<LineChoice>` (`Field`, `Option`,
  `Value`) on `OrderLineDraft`; `ExtraOptions` goes (they are choices with `Field = Ignored`).
- `TrackedOrderLineRequest`: `Personalization`, `Choices: [{ field, option, value }]`, `FontByImage` (the six
  attribute fields and `Figures` go). A typed piece may not send `Ignored` choices; a kept one rides through on its
  line as today's extra options do.
- `TrackedOrderLineDto`: `Choices: [{ field, option, value }]` in `Position` order, replacing the six fields,
  `Figures` and `ExtraOptions`.
- No compatibility shims: nothing is live on these contracts outside this branch.

### 7. The server's checks (`TrackedOrderLineDrafts`)

For each choice of a typed piece, unless the line already holds that exact choice:

- `Option` must be one of the product's variant types filed under `Field`, and `Value` one of that type's values.
- A plating on a product with no plating option has `Option` null and a `Value` from the tenant's list.
- A column the product has no option for takes no choice (`Validation.OrderTracking.Value.NotSold`) — the form draws
  no box there.
- One value per option (`Validation.OrderTracking.Figure.OnePerOption`, reworded for any column).
- Errors are keyed by the choice's place in the request (`Lines[i].Choices[j].Value`), so the form marks the one
  list that is wrong — the second charm, not both. The form sends one entry per list it draws, blank ones included
  (a blank entry is no choice), so the place is the list's. This replaces today's figure key `Lines[i].Figures`.

### 8. Readers

Every reader groups the choices by `Field`: the ikas translator (each variant value one choice, never joined), the
read model and DTO, the Excel (one column per field, values joined with ", " in `Position` order), the report's
plating share (choices with `Field = Plating`), the history parts (`TrackedOrder.Parts`, choices sorted),
`DraftOf` for a resend, the list row's attribute line, the drawer and the duplicate comparison (`setAttributes`;
a column with two values names each by its option, as today's two charms do), and the form.

### 9. The filters

`ITrackedOrderFilter.ChainType / Size / Figure` — on the queries in this branch's uncommitted tree, not at HEAD; the
plan builds on that tree and replaces only its JSON parts — become
`l.Choices.Any(c => c.Field == F && c.Value == v)` inside the one-piece expression. `GetOrderLineChoicesQuery` keeps
answering the web shop's own values per column (every product's, or the picked product's), normalised and
deduplicated per 4.

### 10. The form

One list per option the product files under a column — two charms are two lists labelled by their option, any other
column with two options likewise; a column with one option is one list labelled by the column. The plating keeps its
tenant-list fallback. The form holds and sends choices; `figuresFor` generalises to every column.

### 11. The migration

1. Revert `20261028201032_SplitLineFigures` on KuyumSmartTest (`database update` to the migration before it; its Down
   restores `Figure` from the JSON) and delete the migration and its designer file. PROD never had it.
2. One new migration:
   - `TrackedOrderLines.TenantId` added and filled from each piece's order; the alternate keys and composite FKs.
   - `TrackedOrderLineChoices` created and filled from `Figure`, `ChainType`, `Size`, `Plating`, `StoneStyle`,
     `DesignTemplate` and `ExtraOptions`. In **any** column, a text on a product that files two or more options under
     that column is split on ", " in option order, part *i* under the *i*-th option (the rule the JSON attempt used
     and verified for figures on PROD: 643 single values, 13 joined, every part in its own option's list). On PROD
     and KuyumSmartTest only one product files two options under one column — Çok Charmlı Eş Kolyesi, under Figür
     (read 2026-10-28) — but the rule is general, since the translator joined any column. Every other value becomes
     one row, its `Option` the product's variant type filed under that field whose values hold it, else null. `ExtraOptions` entries become `Ignored` rows with
     their name as the option. Values are whitespace-normalised on the way.
   - **A guard before the drop:** the number of non-blank source values, split parts counted in every column, must
     equal the rows written, or the migration throws and nothing is dropped.
   - Then the old columns are dropped. Down rebuilds them from the rows (multi-values joined with ", ").
   - The data steps are `internal static` SQL taking table names, run in `EXEC(N'…')` (a script applies a migration as
     one batch), and tested on temp tables of the old shape, as `OrderMarkAndDuplicates` and the reverted migration do.
3. Before PROD: the data step dry-run against a copy of PROD's rows (read-only SELECT on PROD into the test DB, or the
   same SELECT logic run read-only on PROD), counts compared.

### 12. A mapping change moves the stored rows

`SetVariantMappingCommand`, when it files a variant type under another column (or under Ignored), also moves every
stored choice of that option: one `ExecuteUpdate` setting `Field` where `TenantId` and `Option` match, in the same
transaction as the mapping. Marked web orders and typed orders follow with it, so a type first met as Ignored and filed
under Boy / ölçü later is found by the size filter on every order. The re-read it already asks for still runs for the
unmarked web orders. Tested: a marked order and a typed order both move.

## Verification

- Backend: the existing order-tracking suite green; new tests for the translator (two charms → two choices, nothing
  joined), the checks (each rule in 7), the filter (one-piece rule, case-insensitive match, either charm), the choice
  list (normalised, deduplicated), the diffed write (an unchanged re-read leaves the change tracker clean and publishes
  nothing), the tenant id propagation (sync and typed paths, and the database refusing a mismatched row), and the
  migration's data step and guard on temp tables, the mapping change moving marked and typed rows (12). Docker on:
  0 skipped.
- Frontend: specs for the grouping helper, the form's lists per option, the web-edit comparison; lint and build.
- The plans and reads of 3, recorded in the doc.
- The 375×667 browser check: the list's three filters, #47's form with two charm lists, a typed order with two charms
  saved and read back.

## Left to the builder

Names of helpers and test files; whether `LineChoice` is a record in Domain or reuses a renamed `LineOption`; the
index choice for the duplicate rule (by its plan); how the form's field state is shaped, as long as it sends the
contract in 6.

## Already done, outside this design

The 38 Excel-imported values the form shows no box for were moved into their orders' notes, on PROD and on
KuyumSmartTest (2026-10-28), so no row will carry them.
