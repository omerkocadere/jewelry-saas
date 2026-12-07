# KuyumSmart

> A multi-tenant B2B SaaS for jewelers: live gold-rate pricing, RFID stock counts, e-invoicing, and AI-generated product photos from a single phone picture. Built with **.NET 10** and **Angular 22**.

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031?logo=angular&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL%20Server-EF%20Core-CC2927?logo=microsoftsqlserver&logoColor=white)
![Tailwind CSS](https://img.shields.io/badge/Tailwind-4-06B6D4?logo=tailwindcss&logoColor=white)
![Tests](https://img.shields.io/badge/backend%20tests-4%2C700%2B-brightgreen)

A jeweler photographs a ring on the counter. Two minutes later there is a studio-quality product image, ready for Instagram, a story, or a web shop. The same system prices every piece from today's gold rate, counts a whole shop window with an RFID reader, and issues the e-invoice when it sells.

It runs in production for jewelers in Turkey. Many tenants share one instance, under strict tenant isolation. The interface is in Turkish, English and German.

![AI Studio: the phone photo on the left, the generated product image on the right](docs/screenshots/ai-studio-before-after.jpg)

![AI Studio: pick a scene, a channel format and how many variations](docs/screenshots/ai-studio-scenes.jpg)

![Product management: live rates in the header, 2,971 products, filters, bulk actions](docs/screenshots/products.jpg)

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/mobile-products.jpg" alt="Product grid on a phone"></td>
    <td width="50%"><img src="docs/screenshots/mobile-counter.jpg" alt="Counter sale on a phone, with barcode and camera scan"></td>
  </tr>
</table>

The jeweler works from a phone at the counter with a customer waiting, so every screen is designed mobile-first.

## Features

- **Live pricing.** A piece's price comes from the current gold rate, karat, weight, labor and margin, and is recalculated every time the piece is opened or scanned. TRY, USD and EUR; karats from 8K to 24K and silver from 800 to 999.
- **Stock and products.** Unlimited products and photos, barcode and QR codes, a recycle bin with 30-day restore, bulk transfer between stores, bulk label printing.
- **RFID inventory.** Scan a whole window in minutes without closing the shop. Missing and surplus pieces are reconciled automatically, with a gram-level report. A separate multi-user QR count runs alongside it and streams live over SSE.
- **Label printing.** ZPL labels for RFID printers (Zebra) and PDF labels, with EPC encoding.
- **Sales, multi-store, cari and kasa.** Counter sales with the metal rate frozen into the record, multiple stores under one account, current accounts, cash drawers and vaults, stock purchases by weight.
- **E-invoice and e-archive.** Turkish e-Fatura / e-Arşiv through the PayFlex provider, including the *özel matrah* special tax base for jewelry. Invoices can be issued by hand or automatically.
- **Online orders.** ikas web-shop sync, an order-tracking board with production stages per piece, and DHL parcel tracking. A new order rings the open browser tabs within two minutes.
- **AI Studio.** Turns one phone photo into studio images across 10 scenes and 4 channel formats (Instagram feed, story, square, web). Prepaid credit wallet, a curated inspiration gallery, a personal library and 4K upscaling.
- **Price screens (TV).** A live buy/sell board for the shop window. The TV pairs with a 6-digit code and shows "ask for the current price" if the rate feed drops, never a stale number.
- **Analytics.** Today / trend / calendar views, stock age, months-of-cover per category, and a plain-language reading of each ranking row.
- **Customer-facing pages.** A live-priced product page opened by barcode, QR, kiosk mode or WhatsApp link.
- **Platform.** Roles per store, SuperAdmin impersonation, subscription billing, a concurrent-session limit, rate limiting, PWA, and MASAK / KVKK compliance (freeze-list refresh job).

![Stock report: stock age and months of cover per category](docs/screenshots/stock-report.jpg)

![RFID count report: found, missing and surplus pieces, matched by karat and category](docs/screenshots/rfid-count.jpg)

![AI Studio library: 265 generated images with scene, 4K badge and favorites](docs/screenshots/ai-studio-library.jpg)

## Tech stack

| Layer | Technology |
| --- | --- |
| Backend | .NET 10, C# 14, ASP.NET Core Minimal API, EF Core (SQL Server), MediatR, FluentValidation, Mapster, Hangfire, QuestPDF, Scalar (OpenAPI) |
| Frontend | Angular 22 (standalone, zoneless, signals, Signal Forms), PrimeNG 22, Tailwind CSS 4, TypeScript 6, RxJS, Orval (generated API client) |
| Data and files | SQL Server, stored procedures for RFID counts, AWS S3 + CloudFront signed URLs |
| Integrations | Harem Altın (live rates), PayFlex (e-invoice), ikas, DHL, fal.ai (Nano Banana), Kie.ai, OpenAI |
| Observability | OpenTelemetry, Serilog, .NET Aspire dashboard |
| Testing | xUnit, Testcontainers (SQL Server), architecture tests, Vitest |
| Delivery | GitHub Actions, IIS (self-hosted), an Azure test site |

## Architecture

```mermaid
flowchart LR
    UI["Angular 22 SPA<br/>PrimeNG · Tailwind · PWA"] -- "REST (Orval client)" --> API[".NET 10 Minimal API<br/>MediatR · FluentValidation"]
    API -- "SSE" --> UI
    DEV["RFID printers · handhelds<br/>TV price screens"] --> API
    API --> DB[("SQL Server<br/>EF Core · tenant filters")]
    API --> S3["AWS S3 + CloudFront"]
    API -- "enqueue" --> HF["Hangfire"]
    HF --> QA["default queue<br/>AI Studio renders"]
    HF --> QI["invoicing queue<br/>auto e-invoice"]
    HF --> QO["order-sync queue<br/>web-shop sync"]
    QA --> AI["fal.ai · Kie.ai · OpenAI"]
    QI --> EF["PayFlex e-invoice"]
    QO --> SH["ikas · DHL"]
    RATES["Live gold rates"] --> API
```

Dependencies flow inward: `Domain` ← `Application` ← `Infrastructure` ← `Api`. Every operation is a MediatR command or query with its own handler and validator; the API layer only maps HTTP to them.

## Engineering highlights

**Backend**
- **Tenant isolation as a design constraint.** Every row is filtered by an EF global query filter fed by a data scope (`None`, `Tenant`, `Platform`). The tenant ID is read from the auth claims, never from the client. A SuperAdmin runs in `Platform` scope and reads no tenant's rows unless the code says `AcrossTenants()`. Architecture tests and 12 test files guard the boundary.
- **Slow work never blocks fast work.** AI renders take minutes; an invoice must go out now. Hangfire runs them on separate queues and separate worker servers, so a render waiting for a worker never holds up an invoice or an order sync. The invoicing worker count is how many tenants are invoiced at once.
- **Money and metal done carefully.** Prices are computed from the live rate at read time, never stored on the piece. A sale freezes the rate, the staff member, the store and the piece's pure-gold ("has") value, so a later rate change or a departed employee never alters history.
- **Turkish e-invoicing.** A SOAP integration against the PayFlex provider, with its quirks documented in a 1,600-line notes file, and the *özel matrah* tax base where VAT applies only to labor, not to the bullion value.
- **AI Studio pipeline.** A vision-LLM planning layer, 10 database-seeded creative directions, a provider abstraction (fal.ai, Kie.ai, OpenAI), and a decimal credit wallet that charges only for delivered images. The image quality standard is written down in [`docs/ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md`](docs/ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md).
- **Real-time without a hub.** Four in-process SSE buses built on `System.Threading.Channels` (for example the QR scan feed, notifications and order arrivals), with a documented path for scaling them out. See [`docs/platform/SSE-SCALING.md`](docs/platform/SSE-SCALING.md).

**Frontend**
- **Modern Angular throughout.** Standalone components, zoneless change detection, signals, Signal Forms, lazy routes, and a PrimeNG preset on Tailwind 4.
- **A generated contract.** The API client is generated from the OpenAPI document with Orval and never edited by hand, so a backend change that breaks a screen fails the build.
- **Built for the counter.** Mobile-first layouts, barcode and camera scanning, PWA, and three languages from one set of translation files.

**Quality**
- 4,700+ backend tests, mostly against a real SQL Server in a Testcontainers container, plus architecture tests that fail on a vocabulary or tenancy violation.
- 2,600+ frontend tests in 220+ spec files with Vitest.
- 227 EF Core migrations, applied to production only through a script that lists what is missing and flags any step that can lose data.
- A written design record for each area under [`docs/`](docs).

## How it is built: AI-assisted, under written rules

Day-to-day development uses Claude Code, held to project rules that live in the repo: [`.claude/CLAUDE.md`](.claude/CLAUDE.md) and per-layer rule files for the backend and frontend, plus a docs-sync skill that keeps `docs/` current after each feature. The rules cover what a session would otherwise get wrong while the build stays green: tenant isolation, generated code, localization in six files, and mobile-first checks. The rules require a clean build, lint, the test suite and a real-browser check before a change counts as done, and AI code reviews run on pull requests.

## By the numbers

| | |
| --- | --- |
| Commits | 2,300+ since November 2025 |
| Backend | 31 domain areas, 320+ MediatR handlers, 48 endpoint groups |
| Frontend | 23 feature areas |
| Tests | 4,700+ backend tests, 2,600+ frontend tests |
| Migrations | 227 |
| Documentation | 40+ design documents in `docs/` |

## Running it

This is a commercial product, so a full local run needs a SQL Server database and third-party keys (live rates, AI providers, AWS) in `src/backend/Api/.env`, which is not in the repository. The test suite needs only Docker:

```powershell
dotnet build src/backend/Api
dotnet test src/backend/Tests          # Docker Desktop must be running
cd src/angular; npm ci; npm run lint; npm run build
```

[`.claude/CLAUDE.md`](.claude/CLAUDE.md) lists the commands and conventions in full.

## Project structure

```
src/backend/Domain          Entities, enums, errors (no dependencies)
src/backend/Application     Commands, queries, handlers, validators (MediatR)
src/backend/Infrastructure  EF Core, migrations, integrations, background jobs
src/backend/Api             Minimal API endpoint groups, auth, localization
src/backend/Tests           xUnit, Testcontainers, architecture tests
src/angular                 Angular app: core, shared, features (23 areas)
docs/                       Design documents per area (AI Studio, RFID, e-invoice, tenancy, ...)
tools/                      Demo-data scripts, load tests, index-usage report
```

## Documentation

| Area | Start here |
| --- | --- |
| Tenant isolation | [`docs/platform/TENANT-ISOLATION.md`](docs/platform/TENANT-ISOLATION.md) |
| AI Studio | [`docs/ai-studio/AI-STUDIO-SYSTEM.md`](docs/ai-studio/AI-STUDIO-SYSTEM.md) |
| RFID and inventory scans | [`docs/rfid/INVENTORY-SCAN.md`](docs/rfid/INVENTORY-SCAN.md) |
| E-invoicing (PayFlex) | [`docs/marketplace/PAYFLEX-EINVOICE-NOTES.md`](docs/marketplace/PAYFLEX-EINVOICE-NOTES.md) |
| Order tracking | [`docs/order-tracking/ORDER-TRACKING.md`](docs/order-tracking/ORDER-TRACKING.md) |
| Price screens | [`docs/price-screens/PRICE-SCREENS.md`](docs/price-screens/PRICE-SCREENS.md) |
| Auth and impersonation | [`docs/auth/IMPERSONATION.md`](docs/auth/IMPERSONATION.md) |

## About

Designed and built by [Ömer Kocadere](https://github.com/omerkocadere), a backend-focused engineer working in C# and .NET: [LinkedIn](https://www.linkedin.com/in/omerkocadere).

The source is published for review as a portfolio piece. See [LICENSE](LICENSE).
