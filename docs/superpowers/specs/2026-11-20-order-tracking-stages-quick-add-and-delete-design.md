# Order tracking: add a production stage on the spot, and delete any stage

Status: draft for the owner's approval. Date: 2026-11-20. Module: order tracking (`docs/order-tracking/ORDER-TRACKING.md`).

## Why

A tenant adds a production stage nearly every day ("03/11 PUNTA", "P18"), so the stage list reaches hundreds.
Two things follow, both from the customer through the owner:

1. The person ticking pieces at the counter has to leave the screen, open the settings, add the stage as `TenantAdmin`,
   come back and tick again. They want to type the new stage where they pick one.
2. Old stages are finished and only bloat every picker. Today a stage a piece stands on cannot be deleted, only turned
   off ("Kullanımda"), and the turned-off ones still sit in their own tab and in the list filter. The customer wants to
   delete them, in use or not, and wants the "Kullanımda" switch gone.

## What changes

**Quick add.** In the stage picker of the list's bottom bar (the ticked pieces) and of a piece in the order drawer, typing
a name no stage has yet makes the first row of the list `‘P19’ aşamasını ekle`. One tap creates the stage and selects it.
A name that already exists (compared the way the list's search folds Turkish letters and case) shows no add row. The bar
still needs its own "Aşamayı ver" tap after the add; the drawer applies at once, as it does for any picked stage.

**Who may add.** Whoever may set a stage may add one: every tenant role. Renaming, recolouring and deleting stay with
`TenantAdmin`. (The owner agreed.)

**Delete anything.** The "Kullanımda" flag (`ProductionStage.IsActive`) is removed everywhere: column, command, DTO,
settings switch and "Eski" tab, the list filter's "Eski aşamaları da göster" switch and its heading group, the drawer's
retired-stage handling. `DeleteProductionStageCommand` no longer refuses with `StageInUse`. The settings tab gains row
checkboxes, a header checkbox that selects every row the search matches, and "delete the selected" with one
confirmation; the single-row delete stays.

**Deleted stages keep their name on the pieces.** A new nullable column on `TrackedOrderLine`, `RetiredStageName`
(`nvarchar(100)`, `ProductionStage.NameMaxLength`), is written when the stage goes: the stage's name is copied to every
piece standing on it, the piece's `ProductionStageId` becomes null, and `StageSetAt` is left alone. The piece keeps
reading "03/11 PUNTA · 03.11", as a neutral grey tag with no colour. While a stage exists its name is read live and
follows a rename; the copy exists only after deletion. `TrackedOrderLine.SetStage` (to a stage or to none) clears it.
One place builds a piece's stage name for the DTO (`TrackedOrderReadModel.Line`); it falls back to the copy.
Choosing "no stage" for a piece that only has a retired name is a real change: `TrackedOrder.SetLinesStage` and
`SetLineStage` skip a piece already at the target, so their test must count a retired name as "not at none", clear it,
and write the usual `StageChanged` history step (a deliberate user action, unlike the quiet delete). *(Call made in
review.)*

**Deleted stages are done, and show nowhere else.** They are not in any picker or in the stage filter. "Stage-less" now
means no stage and no `RetiredStageName`: the list's "Aşama verilmemiş" filter and tag (an open order's piece with only
a retired name shows its grey name, never "Aşama verilmemiş") and the report's "aşamasız" row all use that. A piece on a
deleted stage is therefore counted in no report row. The owner chose this: the stage's work is over, and not even
"aşamasız" is wanted for it.

**Deleting is quiet.** One bulk update, in one transaction, no history line on any order, and no move of an order's last
activity: hundreds of old orders must not read as touched today. Because pieces on an open order vanish from the
workshop report when their stage goes, the confirmation says how many pieces stand on the stage(s) and how many of those
are on open orders. Those counts are read only for the confirmation, not with every setup read. The counts are lines (a
"piece" as the list ticks it and as the old `StageInUse` counted), labelled so they are not read as the report's
quantities; "open" is `Status == Open`. *(Call made in review.)*

**Stages already turned off** are not touched. The migration leaves them as ordinary stages and the customer clears them
with the multi-delete above. (The owner chose this over deleting them in the migration.)

## Goals, non-goals, anti-goals

Goals: a new stage costs a typed name and one tap, from the two pickers, without leaving the screen. Any stage can be
deleted, one or many at a time. A delivered order still reads the stage it was made on.

Non-goals: quick add in the list's multi-select stage filter. Renaming or recolouring from a picker. Undo of a delete.
Showing deleted stages in reports or filters. A history line per order for a delete. An archive screen of deleted stages.

Anti-goals: a staff role that can rename or delete a stage through the add path. A delete that reaches another tenant's
stage or piece. A delete that moves orders' last activity. A piece on a stage that shows as "Aşama verilmemiş" because its
stage was deleted.

## Constraints

Tenant isolation as everywhere (`ITenantScoped`, no client tenant id; the delete and the bulk update run under the
tenant filter). Mobile-first: the add row must be reachable at 375 px with the bottom bar and the on-screen keyboard.
Errors are `Result` values from `OrderTrackingErrors` (`StageInUse` goes; `DuplicateName` stays and the picker reacts to
it by selecting the existing stage). Validators in their own file. All six localization files. The API client is
regenerated, not edited. The migration drops `ProductionStages.IsActive` and adds `TrackedOrderLines.RetiredStageName`;
on PROD it goes through `Manage-KuyumSmart.ps1` choice 4, which flags the drop as losing data (the on/off information,
intended). `docs/order-tracking/ORDER-TRACKING.md` is updated by the `update-reference` skill when the work is done.

## Approaches considered

Quick add: (a) an add row inside the picker, chosen: fewest taps, same place the user is looking. (b) a link to the
settings, rejected: the trip the customer complains about. (c) a small dialog opened from the picker, rejected: an extra
step for one field.

Delete: (a) keep retiring, rejected by the owner. (b) delete and send the pieces to "aşamasız", rejected: an old order
forgets where it was made, and open orders get flagged for a stage the customer deliberately deleted. (c) delete and
keep the name as text on the piece, chosen. (d) copy the name onto every piece whenever a stage is set, rejected: a
rename would have to rewrite them all.

Stages already turned off: (A) delete them in the migration, rejected: customer data, the customer's to choose.
(B) leave them and give the customer a multi-delete, chosen.

## Left to the builder

The add-only command and its route (it must sit with the roles that set a stage, and must not be able to edit or
delete); whether the settings tab's own "add" uses it. The route and cap of the bulk delete, and how the confirmation's
counts are read. Where the shared picker lives (both users are inside order tracking, so its feature folder) and its
exact look. The grey tag's PrimeNG severity. How the bulk update copies each stage's name to its pieces.
