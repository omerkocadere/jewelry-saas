# KuyumSmart

> A multi-tenant SaaS for jewelers: prices from the live gold rate, RFID stock counts, e-invoices, and AI product photos made from one phone picture. Built with **.NET 10** and **Angular 22**.

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031?logo=angular&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL%20Server-EF%20Core-CC2927?logo=microsoftsqlserver&logoColor=white)
![Tailwind CSS](https://img.shields.io/badge/Tailwind-4-06B6D4?logo=tailwindcss&logoColor=white)
![Tests](https://img.shields.io/badge/backend%20tests-4%2C700%2B-brightgreen)

A jeweler takes a photo of a ring at the counter. Two minutes later there is a studio-quality product image, ready for Instagram, a story, or a web shop. The same system prices every piece from today's gold rate, counts a whole shop window with an RFID reader, and issues the e-invoice when a piece is sold.

It runs in production for jewelers in Turkey. "Multi-tenant" means many jewelers (tenants) share one system, and each one can only see its own data. The interface is in Turkish, English and German.

![AI Studio: the phone photo on the left, the generated product image on the right](docs/screenshots/ai-studio-before-after.jpg)

![AI Studio: pick a scene, a channel format and the number of variations](docs/screenshots/ai-studio-scenes.jpg)

![Product management: live rates in the header, 2,971 products, filters and bulk actions](docs/screenshots/products.jpg)

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/mobile-products.jpg" alt="Product grid on a phone"></td>
    <td width="50%"><img src="docs/screenshots/mobile-counter.jpg" alt="Counter sale on a phone, with barcode and camera scan"></td>
  </tr>
</table>

The jeweler uses a phone at the counter while a customer waits, so every screen is designed mobile-first.

## Built with, and why

| Choice | What it is | Why it fits this project |
| --- | --- | --- |
| **Clean Architecture** | Four backend projects: `Domain` ← `Application` ← `Infrastructure` ← `Api`. Code may only depend on the layer inside it. | Business rules know nothing about the database or the web, so they are easy to test and to change. Architecture tests fail the build when a rule is broken. |
| **CQRS with MediatR** | Every use case is one small class: 183 commands (change data) and 140 queries (read data), each with its own handler and validator. | One use case, one file. Shared work does not repeat in every handler: eight pipeline behaviours handle validation, caching, cache invalidation, logging, performance, tenant checks, sort checks and rate locking. |
| **FluentValidation** | Rules for every command and query, in their own files. | The backend is the final judge. Validation in the browser is only there to help the user. |
| **EF Core + SQL Server** | 227 migrations, global query filters, stored procedures for RFID counts. | The query filter adds the tenant check to every query, so one jeweler can never read another's rows. Stored procedures are used where a set-based query is much faster. |
| **Hangfire** | Background jobs saved in SQL Server, running on three separate queues and servers. | An AI image takes minutes, but an invoice must go out now. Separate queues mean a slow render never delays an invoice or an order sync. |
| **Server-Sent Events** | Four in-process event buses on `System.Threading.Channels`. | A simple one-way push for live QR scans, notifications and new orders. No SignalR hub is needed. |
| **Angular 22, PrimeNG, Tailwind** | Standalone components, signals, zoneless change detection, Signal Forms. | Fast on a phone, accessible ready-made components, and styling that stays consistent. |
| **Orval** | The API client is generated from the OpenAPI document. | It is never edited by hand, so the frontend and backend cannot drift apart. A breaking backend change fails the frontend build. |
| **Testcontainers** | xUnit tests that start a real SQL Server in Docker. | Query filters and SQL behave in the tests as they do in production. No in-memory fake. |
| **OpenTelemetry + Serilog** | Traces, metrics and structured logs. | To find out why something is slow in production, not to guess. |
| **AWS S3 + CloudFront** | Product images behind signed URLs. | Images stay private and load fast from a CDN. |

## Features

- **Live pricing.** A piece's price comes from the current gold rate, karat, weight, labor and margin. It is recalculated each time the piece is opened or scanned. TRY, USD and EUR; karats from 8K to 24K and silver from 800 to 999.
- **Stock and products.** Unlimited products and photos, barcode and QR codes, a recycle bin with 30-day restore, bulk transfer between stores, bulk label printing.
- **RFID inventory.** Scan a whole window in minutes, without closing the shop. Missing and surplus pieces are matched automatically, with a report in grams. A separate multi-user QR count runs alongside it and streams live.
- **Label printing.** ZPL labels for RFID printers (Zebra) and PDF labels, with EPC encoding.
- **Sales, multi-store, cari and kasa.** Counter sales that save the metal rate, several stores under one account, customer and supplier accounts, cash drawers and vaults, purchases by weight.
- **E-invoice and e-archive.** Turkish e-Fatura and e-Arşiv through the PayFlex provider, including the *özel matrah* tax base for jewelry. Invoices are issued by hand or automatically.
- **Online orders.** ikas web-shop sync, an order board with a production stage for each piece, and DHL parcel tracking. A new order shows up in open browser tabs within two minutes.
- **AI Studio.** One phone photo becomes studio images in 10 scenes and 4 channel formats (Instagram feed, story, square, web). Prepaid credits, an inspiration gallery, a personal library and 4K upscaling.
- **Price screens (TV).** A live buy/sell board for the shop window. The TV pairs with a 6-digit code. If the rate feed drops, it shows "ask for the current price", never an old number.
- **Analytics.** Today, trend and calendar views, stock age, months of cover per category, and a plain-language note on each ranking row.
- **Customer pages.** A live-priced product page that opens from a barcode, QR code, kiosk mode or WhatsApp link.
- **Platform.** Roles per store, SuperAdmin impersonation, subscription billing, a limit on concurrent sessions, rate limiting, PWA, and MASAK / KVKK compliance (a freeze-list refresh job).

![Stock report: stock age and months of cover per category](docs/screenshots/stock-report.jpg)

![RFID count report: found, missing and surplus pieces by karat and category](docs/screenshots/rfid-count.jpg)

![AI Studio library: 265 generated images with scene, 4K badge and favorites](docs/screenshots/ai-studio-library.jpg)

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

The API layer only turns an HTTP request into a MediatR command or query. The handler does the work, and the pipeline behaviours wrap it.

## Hard problems, and how they are solved

**Keeping tenants apart.** Every row belongs to one tenant, and an EF Core query filter adds that check to every query. The tenant ID comes from the login claims, never from the request. A SuperAdmin works in a separate `Platform` scope and reads no tenant's rows unless the code says `AcrossTenants()`. Architecture tests and 12 test files fail the build if code tries to skip the filter.

**Slow work must not block fast work.** AI renders take minutes, invoices must go out now. They run on separate Hangfire queues and servers. The invoicing worker count sets how many tenants are invoiced at the same time.

**Money and metal.** A price is calculated when a piece is opened, from the live rate, and is never stored on the piece. A sale saves the rate, the staff member, the store and the pure-gold ("has") value of that moment. A later rate change, or an employee who leaves, cannot change history.

**Turkish e-invoicing.** A SOAP integration with the PayFlex provider. Its quirks are written down in a 1,600-line notes file. For jewelry, VAT is charged on labor only, not on the bullion value (*özel matrah*).

**AI Studio.** A vision model plans each image. There are 10 creative directions stored in the database, one interface over three providers (fal.ai, Kie.ai, OpenAI), and a credit wallet that charges only for images that were delivered. The quality standard is written in [`docs/ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md`](docs/ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md).

**Live updates without a hub.** Four in-process event buses push QR scans, notifications and new orders to the browser. The scale-out plan is in [`docs/platform/SSE-SCALING.md`](docs/platform/SSE-SCALING.md).

**A frontend made for the counter.** Mobile-first layouts, barcode and camera scanning, PWA, and three languages from one set of translation files.

## Quality

- 4,700+ backend tests, mostly against a real SQL Server in Docker, plus architecture tests that fail on a tenancy or naming mistake.
- 2,600+ frontend tests in 220+ spec files, with Vitest.
- 227 EF Core migrations. Production gets them only through a script that lists what is missing and warns about any step that can lose data.
- A written design record for each area in [`docs/`](docs).

## How it is built: AI-assisted, under written rules

Day-to-day development uses Claude Code, held to rules that live in the repo: [`.claude/CLAUDE.md`](.claude/CLAUDE.md), rule files for the backend and the frontend, and a skill that keeps `docs/` up to date after each feature. The rules cover what an AI session would otherwise get wrong while the build stays green: tenant isolation, generated code, translations in six files, and mobile-first checks. A change counts as done only after a clean build, lint, the test suite and a check in a real browser. AI code reviews run on pull requests.

## By the numbers

| | |
| --- | --- |
| Commits | 2,300+ since November 2025 |
| Backend | 31 domain areas, 183 commands, 140 queries, 48 endpoint groups |
| Frontend | 23 feature areas |
| Tests | 4,700+ backend, 2,600+ frontend |
| Migrations | 227 |
| Documentation | 40+ design documents in `docs/` |

## Running it

This is a commercial product. A full local run needs a SQL Server database and third-party keys (live rates, AI providers, AWS) in `src/backend/Api/.env`, which is not in the repository. The tests need only Docker:

```powershell
dotnet build src/backend/Api
dotnet test src/backend/Tests          # Docker Desktop must be running
cd src/angular; npm ci; npm run lint; npm run build
```

[`.claude/CLAUDE.md`](.claude/CLAUDE.md) lists all commands and conventions.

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
