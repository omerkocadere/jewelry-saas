---
name: update-reference
description: Keeps docs/ in sync after a feature lands in KuyumSmart. Run it after adding or changing a domain entity, CQRS handler, endpoint group, infrastructure service, config option, or frontend feature — and after any migration or new NuGet/npm package. Also triggers on "update the reference", "sync the docs", "document this feature". Also run it when one or more doc filenames are named on their own — that means auditing those files against today's code, with no diff involved. Do not skip it: these files are what a future session reads instead of the whole codebase.
---

# Update Reference

`docs/` is a map, not a copy of the code. **Never move text out of the code or its comments into a
doc.** The project has a rule, and then everything built by applying it — only the rule belongs here.

**Most changes need no doc edit.** If nothing in `docs/` is now false or missing, say so and stop.
That is the usual and correct answer.

## What belongs in a doc

**One test: could the reader learn this by opening one file?** If yes it does not go in — the filename
does. Every line of code implements some rule, so "what is the rule" on its own lets the whole codebase
back in, restated and rule-shaped. What survives is only what no single file shows:

- **How the parts fit** — the picture the code never states in one place
- **A rule that binds many files** — the invariant every case obeys, and where that kind of thing goes
  (`Domain/{Entity}/`), not what happens to sit there today
- **A trap** — something true the code does not say; it reads fine and is wrong to touch
- **A decision that is not in the code at all** — what was deliberately not built

Everything else is out. Interesting is not enough; useful next session is.

**Never write:** registers — endpoint tables, migration names, entity field dumps, rosters of what
implements an interface · example payloads, prompt strings, transcripts · a paragraph re-explaining a
method body · screen layouts, which control sits where. Name the file that holds the list and stop.
Keep only what the register hid: a route's auth rule, an index's reason to exist, a behaviour the name
does not imply.

**State the rule; do not defend it.** How a decision was reached is not the decision: its date, its
measurement, the bug that proved it, the alternative that lost. A reason earns a place only when it
changes what the reader would do, and then it is one clause — never a paragraph, never the story. This
is the single biggest source of length, because every sentence of it is true.

**Edit, do not append.** Before adding a paragraph, delete the stale one it replaces. There is no line
count to hit — a doc is too long when it carries lines that fail the test. Cut, then report what you cut.

## Which file

`PROJECT-PLAN-REFERENCE.md` is the index: which subsystems exist and where. A new subsystem changes
it; another entity or endpoint inside an existing one does not.

One doc owns a subject — point at it (`> For X, see FILENAME.md`) instead of explaining it twice.
**Do not split a long doc**; cut what fails the test instead. Only a subsystem no doc owns gets a new
file, and it goes in the index **and in this table**, or the next run will never open it. Where a doc
carries its own maintenance rules, those govern **what counts as proof and when to re-check — never how
long it may be**: a rule required to carry an evidence tag keeps the tag, the write-up behind it still
goes. Verify what the code backs, say plainly what you could not. Finished migrations and one-off plans
are not references — propose deleting them.

| Doc | Owns |
| --- | --- |
| `ai-studio/AI-STUDIO-SYSTEM.md` | AI Studio implementation: credits, pipeline, entities, composer, library/export |
| `ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md` | Image-quality standard: model choice, prompt recipe, creative rules |
| `platform/CACHE-SYSTEM.md` | Cacheable queries, `CacheTags`, invalidation |
| `pos/COUNTERPARTY-CURRENT-ACCOUNT.md` | Customer card, CRM, cari ledger, ageing, statement, KVKK consent |
| `pos/VALUABLES-AND-VALUATION.md` | Unbarcoded valuables, coin catalog, fineness and buying-rate arithmetic |
| `pos/VAULT-CASH-SYSTEM.md` | Vaults (kasa/depo/çekmece): drawer balances, movement ledger, user↔vault authorization |
| `pos/POS-SALES-SYSTEM.md` | Sale/purchase documents (fiş): multi-tender, balance invariant, cancellation, bank accounts, what invoicing a fiş adds |
| `pos/STOCK-PURCHASES.md` | Goods bought by weight from a supplier: unbarcoded jewellery in a drawer, the supplier card and who may see it, labelling a piece out, and the stock labour cost that is deliberately not built |
| `SUBSCRIPTION-BILLING-SYSTEM.md` | Plans, limits, billing, `TenantModules`, endpoint-group module gating |
| `marketplace/IKAS-INTEGRATION.md` | ikas orders (live read), stored credentials, and the invoice engine an order and a fiş share (Phase 2): modes, the live lock, duplicates, the orders' automatic run |
| `order-tracking/ORDER-TRACKING.md` | Sipariş Takip: the stored order panel, field ownership between panel and ikas, the sync, address checks, its substring search |
| `marketplace/PAYFLEX-EINVOICE-NOTES.md` | Innova PayFlex e-Fatura/e-Arşiv API: the vendor PDF summarised, and what its test service settled |
| `rfid/INVENTORY-SCAN.md` | `InventoryStock`, RFID/QR scan workflow |
| `PRICING-MODES.md` | `PricingMode`, karat constants, gram vs fixed |
| `platform/IMAGE-MANAGEMENT.md` | Image pipeline, size variants, S3 keys, signed URLs |
| `auth/ROLES-AND-VISIBILITY.md` | The four roles, which question to ask about each, and what a role may see of the tenant's money |
| `auth/COOKIE-AUTH-MIGRATION.md` | Cookie auth, SameSite, CSRF, sign-in, password change and the account's own endpoints |
| `auth/IMPERSONATION.md` | SuperAdmin assuming a tenant user's identity; cookie-claim session lifecycle |
| `auth/CONCURRENT-SESSION-LIMIT.md` | Session version, last-login-wins eviction |
| `auth/CROSS-TAB-AUTH-SYNC.md` | `BroadcastChannel` auth sync between tabs (`core/auth/`) |
| `platform/I18N-GUIDE.md` | i18n setup, language detection, `injectT()` |
| `platform/API-CLIENT.md` | Orval config, generated client structure, tag → service mapping |
| `platform/DESIGN-SYSTEM.md` | PrimeNG-first rule, design tokens, layout patterns |
| `rfid/RFID-DEVICE-PRODUCT-IMAGE.md` | RFID device pairing and its product-image flow |
| `DASHBOARD-THRESHOLDS.md` | The numbers on the owner's reports (`/home`, `/reports/*`) that decide what the reader is told |
| `rfid/ZPL.md` | Zebra ZD621R RFID label printing |
| `platform/PWA-SETUP.md` | Manifest, icons, service worker policy, the static files' cache headers |
| `platform/SSE-SCALING.md` | The SSE buses and how far they scale |
| `platform/RATE-LIMITING.md` | Global budget, named `RateLimitPolicies`, partitions, when an endpoint needs one |
| `TRANSFER-REQUESTS.md` | Inter-store transfer lifecycle, SSE notifications, audit trail |
| `platform/TENANT-ISOLATION.md` | The data scope, the tenant filter and `AcrossTenants()`, tenant-owned tables and their composite keys, background work per tenant, the SQL test fixture, and row-level security (designed, not built) |
| `platform/EF-GLOBAL-QUERY-FILTER-WARNING.md` | `PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning` |
| `KUYUMSMART-CONTEXT.md` | Product positioning and customer-facing feature set |
| `exchange-rates/EXCHANGE-RATE-CONTRACT.md` | `ExchangeRates` writer contract: source/symbol mapping, kg→gram exception |
| `price-screens/PRICE-SCREENS.md` | TV price screens: pairing, the screen's own identity, board composition, currency consent |
| `compliance/MASAK-KVKK.md` | MASAK and KVKK duties for a jeweller, what the platform does about them (the freeze-list screening is built), and what it deliberately does not |

## After a change

1. **Read the code first.** `git diff --stat HEAD`, then open what changed. Wrong names in a reference
   are worse than no reference.
2. **Read the docs that own the area, end to end.** Grep only to chase a name you renamed or deleted
   across all of `docs/`; a stale line names what you did not touch, and a missing rule leaves nothing
   to search for. Ask: is any line false today, and does the code carry a rule or trap no doc states?
   **If nothing is false and nothing is missing, stop and say so** — the usual answer.
3. **Fix only what step 2 found**, stale lines first. Keep heading text stable, anchors link to it.
4. **Check.** Every name, route and path you wrote must exist in source; then read your own diff.

**Never prune here.** Asked on every commit it turns each one into a rewrite — the loop this skill
exists to break.

## Audit — a doc named on its own

Not the procedure above with an extra question. **Judge each paragraph; do not rewrite it** — turning a
bloated paragraph into a better-written bloated one is neither keeping nor cutting. If your diff adds
roughly as many lines as it removes, you proofread instead of auditing.

Work **section by section, front to back**. Every paragraph gets one of three verdicts: it passes the
test and is left alone · it fails and goes · **it is a story with a rule inside — lift the rule out as
one line, then delete the story.** Never keep a passage because a rule is buried in it, and never delete
one before lifting that rule out. Then verify the names, routes and paths still standing exist in
source, and **report the section: what went, what stayed.** A section you passed over without a verdict
is one you did not audit; a section with nothing to cut is a normal outcome — say that.

**When unsure, keep.** Excess costs lines and the next run can still cut it; a trap or a rejected
decision cut by mistake is gone — nothing in the code can re-derive it. Audits erode in one direction
only, so a paragraph you cannot separate from its defense stays, and goes in the report instead.

**You cannot grep for excess** — it is accurate, it reads well, it has no signature. Reading end to end
IS the method.
