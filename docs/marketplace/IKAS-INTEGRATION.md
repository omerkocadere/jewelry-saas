# ikas Integration — Pazar Yeri Siparişlerim

**Last Updated**: October 1, 2026

The shop's online orders from its **ikas** store, read live under **Pazar Yeri Siparişlerim → ikas**. Phase 1 lists orders and answers "has this order been invoiced, and to whom". Phase 2 — issuing the e-Fatura / e-Arşiv through Innova PayFlex — is not built; see [Phase 2](#phase-2--payflex-e-invoicing).

Code: `*/Marketplace/` in each backend layer (`Api/Endpoints/MarketplaceIkas.cs`), `features/marketplace/` in Angular.

---

## Rules

- **Nothing about an order is stored.** Lists, orders and invoice PDFs are read from ikas on request and discarded; the rows carry customers' addresses and TCKN. The only stored row is `MarketplaceConnection` — tenant, channel, Client ID, encrypted secret — unique per (tenant, channel). Nothing is cached through the pipeline either.
- **Filters apply as they change**, through `TableState`'s debounce like every other list — a typed order number is one call, not one per key, and search waits for two characters. A hand-picked range is asked only once both ends are in; until then the list keeps its last answer. **Yenile** asks the same question again and re-reads *today*, so a page left open overnight moves to the new day. This stays far below ikas's 50 calls per 10 s, and an empty answer is a success — it does not count toward the failure rate at which ikas blocks an app.
- **No retries** — ikas blocks an app for an hour when too many of its calls fail — except one: an expired token (`LOGIN_REQUIRED` or 401) is dropped and the call repeated once.
- **Access**: the `Marketplace` plan module (endpoint group `RequiredModule`, see [SUBSCRIPTION-BILLING-SYSTEM.md § Module gating](../SUBSCRIPTION-BILLING-SYSTEM.md#module-gating)). Every tenant role reads; only `TenantAdmin` connects, replaces or removes the credentials, and saving them is rate-limited per tenant (`IntegrationCredentials`) because each save is a live login attempt at ikas.
- **Days are the shop's.** `From`/`To` are calendar days converted with `DateOnly.AtShopMidnight()` (Europe/Istanbul), sent as `[From, To + 1)`. UTC midnight would move a 01:30 order into the previous day.

## Traps

- **"No invoice" means "none recorded in ikas".** An invoice cut in another program and never written back to ikas does not exist as far as this screen can tell — the UI says exactly that. On the first live store, none of 2,926 orders had one.
- **ikas reports a bad token as HTTP 200** with `errors[].extensions.code = "LOGIN_REQUIRED"`; a malformed query is HTTP 400 (`GRAPHQL_VALIDATION_FAILED`). Status codes alone decide nothing.
- **`orderedAt` filters are epoch milliseconds**, and a line's `taxValue` is a VAT *percentage*.
- **A line's `finalPrice` already carries its share of the order's discounts and interest** (it sums to `totalFinalPrice`). Showing it and then the adjustments counts them twice. A line is drawn as `discountPrice ?? price` × quantity (they sum to `totalPrice`), then shipping and adjustments, then the total; VAT is inside the prices and is shown after the total as *included*. Prices were read as per piece; no live order had more than one piece on a line to confirm it.
- **No marketplace error may be a 401** — the Angular interceptor ends the session on 401. ikas refusing the stored credentials is a 409.
- **`downloadOrderInvoice` was never seen returning.** No store had an invoice to try; the client accepts both an https URL and base64 content. An invoice URL is fetched only from `Ikas:InvoiceHostSuffixes`, **without** the bearer token, size-capped, and must start with `%PDF`. The client's handler never follows a redirect by itself; `IkasClient` follows up to three, re-checking https and the host at every hop. Verify against a real invoice before relying on it.
- **Search travels as a GraphQL variable**, never interpolated into the document.

## Stored credentials

- **AES-256-GCM** (`AesGcmSecretProtector`) with the purpose `marketplace-connection:{tenantId}:{channel}` as associated data, so a value copied to another tenant's row does not decrypt. Not ASP.NET DataProtection, whose key ring is shared with the auth cookies and machine-bound on IIS.
- **`SecretProtection__Key` is per environment and required at startup** (`src/backend/README.md`). A secret written under another key does not decrypt; the connection then reads `RequiresReconnect` and the owner connects again. That is also why a test database restored from prod can never reach a real shop.
- **Connect verifies before it stores** — a pair ikas refuses is never saved.
- **The secret never comes back**: no DTO carries it, `IkasCredentials.ToString()` redacts it, and no log line holds the token, the secret or a response body.
- **The access token lives in L1 only** (HybridCache with `DisableDistributedCache`), never Redis, keyed on the connection's `VerifiedAt` so new credentials start a new token. The cache factory throws on failure so a failed login is never cached.

---

## Phase 2 — PayFlex e-Invoicing

Not built. Everything needed to start is in the repository; there is no file to hand over.

- **PayFlex reference**: [PAYFLEX-EINVOICE-NOTES.md](PAYFLEX-EINVOICE-NOTES.md) — the ClientInterface v1.2.25 PDF summarised.
- **Mapping to start from**: `TrackNumber` = the ikas order id — our own key for `InvoiceInquiry`, `DownloadInvoice` and `CancelInvoice`. PayFlex does not promise to refuse a repeated `TrackNumber`, so look it up before any resend, and store the attempt (the one exception to "nothing about an order is stored"). Individual buyer → e-Arşiv; a buyer with a VKN → `CustomerInquiry` first to learn whether they are an e-Fatura taxpayer. Evaluate the special tax base (`özel matrah`) codes for gold and silver lines. After issuing, fetch the PDF with `DownloadInvoice` and record it on the order with ikas `addOrderInvoice`, so ikas — and this screen — show it.
- **Ask the user first**: PayFlex **test** credentials (InstitutionId, username, password); the invoice number prefix; e-Arşiv delivery (e-mail / SMS / paper); and the **duplicate rule** — invoices are cut elsewhere today, so either a start date from which we invoice, or a per-order "invoiced elsewhere" mark.
- **Open decision**: whether issuing invoices belongs to `Marketplace` or is a module of its own.
