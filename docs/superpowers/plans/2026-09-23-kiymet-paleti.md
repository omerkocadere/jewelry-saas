# Kıymet Paleti Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A valuable is added by tapping a tile — no modal per line — on the POS counter and in the
drawer dialogs, with prices from one board request.

**Architecture:** A backend price board prices every quotable valuable in one call. A shared
`ValuablePalette` (tiles) and `ValuableQuickAdd` (tiles + inline amount) are composed under the
existing `KindButtons` grid, which moves to `shared/valuables`. POS writes taps into `SaleDraft`
through new per-valuable line helpers; the dialogs remain for editing, rails and unpriced fallback.

**Tech Stack:** .NET 10 Minimal API + MediatR, Angular 22 (signals, Signal Forms), PrimeNG 22,
Tailwind v4, Vitest via `ng test`, Orval.

**Spec:** `docs/superpowers/specs/2026-09-23-kiymet-paleti-design.md`

## Global Constraints

- Mobile-first: verify every screen at 375×667 before calling it done.
- Never hand-edit `src/angular/src/app/core/api/` — regenerate with `npm run api` (backend running).
- Colours only from the design-system tokens; `text-sm` floor; no `dark:`; targets ≥ 24 px.
- All UI copy in tr-TR, en-US, de-DE.
- Commands are `lastValueFrom`, reads `rxResource`; resource values read via `hasValue()`/`valueOr`.
- Commit only when the user asks.

## Review Focus

1. Board still loading or feed down when a tile is tapped → the line must not be added at 0; the
   dialog opens preset on that valuable.
2. Sell-side "+" (tile or row stepper) past what the drawer holds → refused before the basket grows.
3. A tile tapped for a valuable already on the basket at a negotiated price → quantity changes, the
   negotiated price stays.
4. A tile of another fiş kind (silver on a gold fiş) → mixed-kind warning, nothing added.
5. Money at par in the amount box → pre-filled with the residual owed on that side, never the other.

---

### Task 1: Backend price board

**Files:**
- Create: `src/backend/Application/Valuables/GetPriceBoard/GetPriceBoardQuery.cs`
- Modify: `src/backend/Api/Endpoints/Valuations.cs`
- Test: `src/backend/Tests/Valuables/PriceBoardTests.cs`

**Interfaces:**
- Produces: `GET /api/Valuations/board?Side={Buy|Sell}&QuoteIn={TRY|USD|EUR}` →
  `BoardPriceDto[]` where `BoardPriceDto(ValuableRefDto Valuable, decimal? UnitPrice, decimal? RateUsed)`.

- [ ] Write `PriceBoardTests`: a recording fake `IValuationService`, `StubGoldCoinCatalog` with one
  active and one inactive coin. Assert: every TRY/USD/EUR cash, every active coin (not the inactive),
  every `GoldBarKarats`, every `GoldKarats` scrap, every `SilverBarKarats` bar appears once; each call
  used quantity 1 and the requested side and currency; an unquoted result maps to `UnitPrice == null`.
- [ ] Run `dotnet test src/backend/Tests --filter PriceBoardTests` → fails (type missing).
- [ ] Implement the query + handler (loops `IValuationService.ValueAsync`), map endpoint `board`.
- [ ] Tests green; `dotnet build src/backend/Api` clean.

### Task 2: Regenerate client + price board on the client

**Files:**
- Regenerate: `src/angular/src/app/core/api/**`
- Create: `src/angular/src/app/features/pos/shared/price-board.ts`

**Interfaces:**
- Produces: `injectPriceBoard({ side, quoteIn, active }): PriceBoard` with
  `priceOf(ref: ValuableRef): number | null`, `refresh(): void`, `loaded: Signal<boolean>`.
  Par money answers 1 without the board.

- [ ] Start backend, `npm run api`, confirm `getPriceBoard` exists.
- [ ] Implement `injectPriceBoard` (rxResource; `interval(15s)` reload while `active`).

### Task 3: Move `KindButtons` to shared, add `active` compact strip

**Files:**
- Move: `features/pos/shared/kind-buttons/*` → `shared/valuables/kind-buttons/*`
- Modify: `pos-screen.ts` import.

**Interfaces:**
- Produces: `<app-kind-buttons [options] [active] (picked)>`; `active: T | null` renders the compact
  one-row strip with the active chip pressed (`aria-pressed`).

- [ ] Extend `kind-buttons.spec.ts`: with `active` set, the strip renders and the active button has
  `aria-pressed="true"`; picking the active emits it again.
- [ ] Implement; spec green.

### Task 4: `ValuablePalette` + `ValuableQuickAdd`

**Files:**
- Create: `shared/valuables/valuable-palette/{valuable-palette.ts,.html,palette-tiles.ts,palette-tiles.spec.ts}`
- Create: `shared/valuables/valuable-quick-add/{valuable-quick-add.ts,.html}`
- Modify: `shared/valuables/valuable.ts` (add `valuablesOf(kind, coins)`), i18n ×3.

**Interfaces:**
- `valuablesOf(kind: ValuableKind, coins: readonly GoldCoinDto[]): ValuableRef[]`
- `paletteTiles(refs, { stock?, added, price? }): { shown: PaletteTile[]; hidden: PaletteTile[] }`
- `<app-valuable-palette [kind] [stock]? [added] [prices]? [currency]? [selected]? (picked)>`
- `<app-valuable-quick-add [kind] [stock]? [added] [prices]? [currency]? [suggestedAmount]? (entered)>`
  with `entered: { ref: ValuableRef; quantity: number; replace: boolean }`.

- [ ] Spec `paletteTiles`: stocked tiles shown, zero-stock tiles hidden; with no stock nothing hidden;
  badge from `added`; price attached.
- [ ] Implement palette + quick add (piece → `{quantity: 1, replace: false}`; weighed/money → amount
  box, `{quantity, replace: true}`, max = stock + already added).

### Task 5: POS wiring

**Files:**
- Modify: `features/pos/shared/sale-draft.ts` (+ spec), `pos-screen.{ts,html}`,
  `basket-lines/{basket-lines.ts,.html,basket-rows.ts}`, `item-dialog.ts`, `tender-dialog.ts`, i18n.

**Interfaces:**
- `SaleDraft.itemLineOf(ref): number`, `tenderLineOf(ref): number`,
  `setItemQuantity(index, quantity)`, `setTenderQuantity(index, quantity)`.
- `BasketRow.step: { readonly canIncrease: boolean } | null`; `BasketLines (stepped) {index, delta}`.
- Dialog input `preset: { ref: ValuableRef; quantity: number } | null`.

- [ ] Spec: `itemLineOf` skips product lines; `tenderLineOf` skips rails; set quantity keeps price.
- [ ] Implement POS: trays, entries, fallback to dialog, row steppers, haptic.

### Task 6: Vault dialogs on the palette

**Files:**
- Modify: `vault-movement-dialog.{ts,html}`, `transfer-dialog.{ts,html}`, `count-line-dialog.{ts,html}`,
  `valuable-lines/{valuable-lines.ts,.html}`; delete `valuable-select/valuable-select.*`.

- [ ] Lines model: `enterLine(lines, entry, namer)` / `stepLine(lines, index, delta, namer)` pure +
  spec; list gets −/+ for pieces; submit requires ≥ 1 line.

### Task 7: Phone action bar

**Files:** `pos-screen.{ts,html}`, i18n.

- [ ] `lg` below: collapsed summary + blocking hint + complete; expand toggle.

### Task 8: Verify + docs

- [ ] `dotnet build`, `dotnet test`, `npm run lint`, `npm run build`, `ng test`.
- [ ] Playwright 375×667: POS 2 Yeni Çeyrek + 1 Yeni Yarım + 5 gr 22K; vault movement 3 çeyrek.
- [ ] `update-reference` skill: POS-SALES-SYSTEM.md, VAULT-CASH-SYSTEM.md.
