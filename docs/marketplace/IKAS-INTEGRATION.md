# ikas Integration — Pazar Yeri Siparişlerim

**Last Updated**: October 1, 2026

The shop's online orders from its **ikas** store, read live under **Pazar Yeri Siparişlerim → ikas**. Phase 1 lists orders and answers "has this order been invoiced, and to whom". Phase 2 — issuing the e-Fatura / e-Arşiv through Innova PayFlex — is not built; see [Phase 2](#phase-2--payflex-e-invoicing).

Code: `*/Marketplace/` in each backend layer (`Api/Endpoints/MarketplaceIkas.cs`), `features/marketplace/` in Angular.

---

## Rules

- **Nothing about an order is stored.** Lists, orders and invoice PDFs are read from ikas on request and discarded; the rows carry customers' addresses and TCKN. The only stored row is `MarketplaceConnection` — tenant, channel, Client ID, encrypted secret — unique per (tenant, channel). Nothing is cached through the pipeline either. The one thing held is a search's ranked list rows — number, name, phone, e-mail, never an address — in this process's memory only (L1, never Redis), keyed by the connection and the question, for `Ikas:SearchLifetime` (5 min): see *A search is ranked* below.
- **The period is the list's tab, the rest are filters.** A period asks at once; the search and the parcel state go through `TableState`'s debounce, search from two characters. A hand-picked range is asked only once both ends are in. The panel's refresh also re-reads *today*, so a page left open overnight moves to the new day.
- **Each period's count is one ikas call for all periods** — `GET orders/counts`, an aliased `listOrder { count }` per period, under the filters the list last applied, so picking a period costs no call. The screen sends the periods (`DayRange`, `2026-09-29/2026-10-01`): what "this week" means lives only in `date-presets.ts`. An empty answer is a success to ikas — it does not count toward the failure rate at which ikas blocks an app.
- **ikas's budget, per app** ([rate limits](https://builders.ikas.com/docs/admin-api/rate-limits), read 2026-10-01): 50 requests per 10 seconds, a 429 past it; an error rate over 25% in the last hour blocks the app for an hour. Every shop brings its own app, so the budget is the shop's — and every call this screen makes spends it.
- **No retries** — a 429 counts toward that error rate — except one: an expired token (`LOGIN_REQUIRED` or 401) is dropped and the call repeated once. Calls refused together drop the token only while it is still the refused one, so one that another call has just refreshed is never thrown away.
- **Access**: the `Marketplace` plan module (endpoint group `RequiredModule`, see [SUBSCRIPTION-BILLING-SYSTEM.md § Module gating](../SUBSCRIPTION-BILLING-SYSTEM.md#module-gating)). Every tenant role reads; only `TenantAdmin` connects, replaces or removes the credentials, and saving them is rate-limited per tenant (`IntegrationCredentials`) because each save is a live login attempt at ikas. A suspended shop still reads its orders (`/api/marketplace` is a read-only path); a platform admin reaches the screen only while impersonating (`tenantRoleGuard`).
- **Days are bounded** to the years 2000–2099 (`IkasOrderFilterRules.FirstDay`/`LastDay`): the calendar's own edges have no next or Istanbul midnight, and would be a 500.
- **Days are the shop's.** `From`/`To` are calendar days converted with `DateOnly.AtShopMidnight()` (Europe/Istanbul), sent as `[From, To + 1)`. UTC midnight would move a 01:30 order into the previous day.

## Traps

- **"No invoice" means "none recorded in ikas".** An invoice cut in another program and never written back to ikas does not exist as far as this screen can tell — the UI says exactly that. On the first live store, none of 2,926 orders had one.
- **ikas reports a bad token as HTTP 200** with `errors[].extensions.code = "LOGIN_REQUIRED"`; a malformed query is HTTP 400 (`GRAPHQL_VALIDATION_FAILED`). Status codes alone decide nothing.
- **`orderedAt` filters are epoch milliseconds**, and a line's `taxValue` is a VAT *percentage*.
- **A line's `finalPrice` already carries its share of the order's discounts and interest** (it sums to `totalFinalPrice`). Showing it and then the adjustments counts them twice, so the DTO does not carry it. A line is drawn as `discountPrice ?? price` × quantity (they sum to `totalPrice`), then shipping and adjustments, then the total; VAT is inside the prices and is shown after the total as *included*. Prices were read as per piece; no live order had more than one piece on a line to confirm it.
- **ikas does not keep an order's three states consistent.** A cash-on-delivery order cancelled before delivery keeps payment `WAITING`, and `cancelledAt` stays empty. The order's own `status` decides: a cancelled order reads cancelled everywhere and its untaken payment "not collected" (`orderTags` in `ikas-labels.ts`) — never "awaiting payment".
- **No marketplace error may be a 401** — the Angular interceptor ends the session on 401. ikas refusing the stored credentials is a 409.
- **`downloadOrderInvoice` was never seen returning.** No store had an invoice to try; the client accepts both an https URL and base64 content. An invoice URL is fetched only from `Ikas:InvoiceHostSuffixes`, **without** the bearer token, size-capped, and must start with `%PDF`. The client's handler never follows a redirect by itself; `IkasClient` follows up to three, re-checking https and the host at every hop. Verify against a real invoice before relying on it.
- **Search travels as a GraphQL variable**, never interpolated into the document — the counts document varies only in its aliases.
- **ikas folds its own text, not the search term, and never matches two words together.** It matches any part of a word, without diacritics, in the order number and the customer account's name, e-mail and phone — but "Başak" finds nothing where "basak" finds her. So `IkasSearchText` folds what was typed; of several words ikas is asked how many orders each is in (one aliased call) and then for the rarest — "gmail ayse" reads the Ayşes, not every gmail address — while the other words are matched here, and a counted word in no order ends the search. Each counted word is a search at ikas inside that call, so at most four are counted (`CountedWords`, the longest — a one-letter word is never the rarest); the rest are matched here like the others. A phone is matched by its digits on this side too, however it was stored ("+90 532 320 07 41" holds "3200741").
- **A search is ranked, so every match is read.** ikas sorts by date only, and "4545" means order #4545 before any phone holding 4545: the word count — or, for one word, the first page — says how many matches there are, and the pages are read at once, and `IkasSearchText.Rank` orders them — the typed order number, a number it is part of, the name, the e-mail, the phone — newest first within each. The page and the total come from this side. Past ten pages the answer carries `SearchScanLimit` and the screen says where it stopped; the counts read as floors ("61+"). **That reading answers the search's later pages**: page one always reads ikas — it is the question asked, or a refresh — and keeps the ranked rows for `Ikas:SearchLifetime`; pages after it are cut from them, so paging a broad search on a desk, or scrolling it on a phone, costs ikas nothing rather than ten calls a page. A desk's refresh on a later page shows that reading until it lapses; page one is always live. The counts are not kept: they are asked only when the question changes or the list is refreshed.
- **ikas does not search the billing address.** A name that is only on an order's bill — the customer's account is under another name — is not found by any search, one word or several.
- **The phone and the e-mail are searched but not listed**, so a row can match on something it does not show. The server says where (`IkasOrderListItemDto.MatchedOn`, from `IkasSearchText.HiddenMatch` — the phone by its digits, else the e-mail) and the row shows it.

## Stored credentials

- **AES-256-GCM** (`AesGcmSecretProtector`) with the purpose `marketplace-connection:{tenantId}:{channel}` as associated data, so a value copied to another tenant's row does not decrypt. Not ASP.NET DataProtection, whose key ring is shared with the auth cookies and machine-bound on IIS.
- **`SecretProtection__Key` is per environment and required at startup** (`src/backend/README.md`). A secret written under another key does not decrypt; the connection then reads `RequiresReconnect` and the owner connects again. That is also why a test database restored from prod can never reach a real shop.
- **Connect verifies before it stores** — a pair ikas refuses is never saved. A token proves the pair; one order read with it proves the app may read orders. ikas refusing that read (not throttling it, not being down) is `Marketplace.Ikas.OrdersNotReadable`, a 400 that tells the owner to give the app access to orders — the code ikas answers with is logged, since no store without that access was ever tried.
- **The secret never comes back**: no DTO carries it, `IkasCredentials.ToString()` redacts it, and no log line holds the token, the secret or a response body.
- **The access token lives in L1 only** (HybridCache with `DisableDistributedCache`), never Redis, keyed on the connection's `VerifiedAt` so new credentials start a new token. The cache factory throws on failure so a failed login is never cached.

---

## Phase 2 — PayFlex e-Invoicing

Not built. Everything needed to start is in the repository; there is no file to hand over.

- **PayFlex reference**: [PAYFLEX-EINVOICE-NOTES.md](PAYFLEX-EINVOICE-NOTES.md) — the ClientInterface v1.2.25 PDF summarised.
- **Mapping to start from**: `TrackNumber` = the ikas order id — our own key for `InvoiceInquiry`, `DownloadInvoice` and `CancelInvoice`. PayFlex does not promise to refuse a repeated `TrackNumber`, so look it up before any resend, and store the attempt (the one exception to "nothing about an order is stored"). Individual buyer → e-Arşiv; a buyer with a VKN → `CustomerInquiry` first to learn whether they are an e-Fatura taxpayer. Evaluate the special tax base (`özel matrah`) codes for gold and silver lines. After issuing, fetch the PDF with `DownloadInvoice` and record it on the order with ikas `addOrderInvoice`, so ikas — and this screen — show it.
- **Ask the user first**: PayFlex **test** credentials (InstitutionId, username, password); the invoice number prefix; e-Arşiv delivery (e-mail / SMS / paper); and the **duplicate rule** — invoices are cut elsewhere today, so either a start date from which we invoice, or a per-order "invoiced elsewhere" mark.
- **Open decision**: whether issuing invoices belongs to `Marketplace` or is a module of its own.
