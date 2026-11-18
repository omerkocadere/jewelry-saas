# PayFlex e-Fatura / e-Arşiv Integration Notes

**Last Updated**: October 6, 2026 (what the test service settled, counter sales and 808 included — §9.0)

Reference for **Phase 2 of the ikas integration** ([IKAS-INTEGRATION.md](IKAS-INTEGRATION.md)): issuing Turkish e-Fatura and e-Arşiv invoices through Innova PayFlex for orders pulled from ikas — built on it in `Infrastructure/Services/Invoicing/PayFlex/`. It distils the vendor spec *PayFlex e-Fatura – e-Arşiv ClientInterface ISD 1.2.25* (135 pages, Turkish) so the implementer never needs the PDF open. Every section and table cites its source page as `(PDF p. N)`. Where the PDF is silent, ambiguous or contradicts itself, this document says so rather than filling the gap; where the test service has since answered, **[§9.0](#90-settled-by-the-test-service)** says what it answered, and wins over the PDF. Paragraphs marked **Our note** are implementation guidance from us, not from PayFlex.

> **Reading conventions**
> - **Req.** is the PDF's *Zorunluluk* column: `Yes` = *Evet*, `No` = *Hayır*; conditions are translated in the cell.
> - **e-F / e-A** reproduce the PDF's *E-Fatura* / *E-Arşiv* columns (`+` / `−`). The PDF gives no legend; they read as "applies / does not apply".
> - Types are written as the PDF prints them (`string`, `int`, `long`, `DateTime`, `Boolean`, `İnt?` …). The live WSDL is authoritative for exact names, casing and types.
> - **Spec age:** the newest revision entry is dated 27.06.2019 (PDF p. 15). Every code list below is as of that version.

---

## Table of Contents

1. [What PayFlex Is and the Two Invoice Kinds](#1-what-payflex-is-and-the-two-invoice-kinds)
2. [Environments and Transport](#2-environments-and-transport)
3. [Operations](#3-operations)
4. [The Invoice Payload](#4-the-invoice-payload)
5. [Code Tables](#5-code-tables)
6. [Tax Specifics for a Jeweler](#6-tax-specifics-for-a-jeweler)
7. [Idempotency, Duplicates and Inquiry](#7-idempotency-duplicates-and-inquiry)
8. [Errors and Retries](#8-errors-and-retries)
9. [Open Questions for Phase 2](#9-open-questions-for-phase-2)

---

## 1. What PayFlex Is and the Two Invoice Kinds

(PDF p. 22–23, 74–76, 82–84, 102–103)

PayFlex e-Solutions is Innova's e-invoice platform. The PDF documents its **ClientInterface** module: the web service an ERP calls to send and receive invoices. PayFlex sits between the taxpayers (*mükellef*) and GİB (*Gelirler İdaresi Başkanlığı*) (topology diagram, PDF p. 22–23). In PayFlex's vocabulary, KuyumSmart is "the ERP".

What PayFlex does after it accepts a send (PDF p. 74–76):

- **e-Fatura:** splits the batch per receiver, seals it (*mühürlenir*), wraps it in envelopes (*zarf*) in GİB's format, queues the envelopes for GİB and answers `0000`. Delivery to the receiver happens later, asynchronously.
- **e-Arşiv:** builds the UBL-TR invoice, queues it for the e-Arşiv report (*E-Arşiv raporu*) and answers `0000`.

### The two kinds — `InvoiceMembershipType` (PDF p. 102–103)

| Code | Name | Açıklama |
| ---- | --------------- | ----------------- |
| 1 | `EInvoiceType` | E-Fatura Faturası |
| 2 | `EArchiveType` | E-Arşiv Faturası |

### What differs between them (PDF p. 27–28, 76, 82, 84, 92)

| Aspect | e-Fatura | e-Arşiv |
| --- | --- | --- |
| Addressing | The receiver's GİB mailbox: `ReceiverAlias` (*etiket*, *posta kutusu*) is required | `ReceiverAlias` is marked `−` |
| Delivery to the buyer | Through GİB to the receiver's mailbox | `InvoiceSendType`: e-mail or paper; optional SMS via `SmsConfigurationInfo` |
| Sale type | `InvoiceSaleType` is marked `−` | `InvoiceSaleType` is required: 1 normal sale, 2 internet sale |
| When it counts as sent | Not until the receiver's mailbox returns its receipt (*alındı*) message (p. 82) | The PDF says only "queued for the e-Arşiv report" (p. 76) |
| Buyer accept/reject | Commercial scenario (`ProfileID` 2, *Ticari*) invoices wait for the receiver to accept or reject (p. 84) | No such flow is documented |
| Cancel through the API | No operation exists | `CancelInvoice` (p. 92) |

### How the kind is chosen

- **We tell the service.** `OutgoingInvoiceHeader.InvoiceMembershipType` is required for both kinds (PDF p. 28). The PDF documents no automatic selection by PayFlex.
- **Finding out whether the buyer is an e-Fatura taxpayer:** `CustomerInquiry` takes a list of tax IDs and returns their mailboxes (PDF p. 73). `GetCustomers` returns the full list of e-Fatura taxpayers and their aliases (PDF p. 87).
- **What a wrong choice costs:** an e-Fatura whose receiver is not an e-Fatura member fails on its own while the rest of the batch goes through (PDF p. 75). The matching code is `0003` *Alıcı efatura üyesi değil.* (PDF p. 100).
- **Not in the PDF:** the regulatory rule that decides when e-Fatura is mandatory and when e-Arşiv is allowed (for example "a registered buyer must get an e-Fatura"). It has to be confirmed; see [§9](#9-open-questions-for-phase-2).
- **The scenario (`ProfileID`) is a separate axis.** `ScenarioType` has four values: 1 Basic/Temel, 2 Commercial/Ticari, 3 Custom/İhracat, 4 TaxFree/YolcuBeraber (PDF p. 102). **There is no e-Arşiv scenario** in the enum, and the strings `TEMELFATURA`, `TICARIFATURA` and `EARSIVFATURA` appear nowhere in the PDF. The only UBL `ProfileID` strings it names are `IHRACAT` (PDF p. 109) and `YOLCUBERABERFATURA` (PDF p. 106). The PDF does not say which `ProfileID` an e-Arşiv invoice carries — the test service does, [§9.0](#90-settled-by-the-test-service).

---

## 2. Environments and Transport

(PDF p. 22–24, 131–132)

### Endpoints (PDF p. 22)

| Environment | URL | Note |
| --- | --- | --- |
| Test | `https://efaturatest.innova.com.tr/ClientInterfaceService` | |
| Production (*gerçek ortam*) | `https://efatura.innova.com.tr/ClientInterfaceService` | |
| WSDL, online | `https://efaturatest.innova.com.tr/ClientInterfaceService?singleWsdl` | Only the **test** WSDL URL is given; no production WSDL URL is printed |
| WSDL, file | `ClientInterfaceService.wsdl` | Referenced as an attachment, but in this copy it is only a file icon: **no file is embedded** in the PDF |

For test and production authorisation, the PDF says to get information from `Innova-FTA-ESolutions@innova.com.tr` or `info@innova.com.tr` (PDF p. 22).

### Protocol (PDF p. 22, 131–132)

- **SOAP.** The only wire-level samples (`GetCustomers`, PDF p. 131–132) are SOAP 1.1 envelopes (`http://schemas.xmlsoap.org/soap/envelope/`). No REST or JSON interface is mentioned.
- **Namespaces in the samples:** operation elements use `http://tempuri.org/` (prefix `tem`); DTO elements use `http://schemas.datacontract.org/2004/07/PayFlex.EFatura.ClientInterface.Contract.DTO` (prefix `pay`); `GetCustomers` paging fields use `…Contract.DTO.GetCustomers` (prefix `pay1`). The SGK examples use `pay2` for invoice elements and `arr:string` for string arrays (PDF p. 132–133).
- **Shape:** the SOAP `Header` is empty. Credentials travel inside the body, in `request/Header` (the `RequestHeader` below). No WS-Security and no HTTP authentication is mentioned.
- **Methods** are documented as C#-style signatures, e.g. `public SendInvoicesResponse SendInvoices(SendInvoicesRequest request)`.
- **Not specified:** `SOAPAction` values, TLS requirements, timeouts, rate limits, maximum message size (only code `0007` *Dosya boyutu büyük* hints that a limit exists), IP allow-listing, character encoding.

Sample envelope, as printed (PDF p. 131). The `?` placeholders are the PDF's; **the PDF contains no sample credentials**.

```xml
<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/"
    xmlns:tem="http://tempuri.org/"
    xmlns:pay="http://schemas.datacontract.org/2004/07/PayFlex.EFatura.ClientInterface.Contract.DTO"
    xmlns:pay1="http://schemas.datacontract.org/2004/07/PayFlex.EFatura.ClientInterface.Contract.DTO.GetCustomers">
  <soapenv:Header/>
  <soapenv:Body>
    <tem:GetCustomers>
      <tem:request>
        <pay:Header>
          <pay:InstitutionId>?</pay:InstitutionId>
          <pay:OriginatorUserId>?</pay:OriginatorUserId>
          <pay:Password>?</pay:Password>
          <pay:Username>?</pay:Username>
        </pay:Header>
      </tem:request>
    </tem:GetCustomers>
  </soapenv:Body>
</soapenv:Envelope>
```

**Our note:** the `?singleWsdl` URL and the `schemas.datacontract.org/2004/07/…` namespaces are WCF conventions, and the sample's header elements are in alphabetical order (the DataContract default). Generate the client from the live WSDL rather than hand-writing envelopes; element order and exact casing come from there.

### Authentication — `RequestHeader` (PDF p. 23)

Present on every request object. The PDF calls it "the object carrying the properties common to all request objects".

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `InstitutionId` | long | Yes | Institution code (*Kurum kodu*) |
| `UserName` | string | Yes | User code of the person performing the operation |
| `Password` | string | Yes | User password |
| `OriginatorUserId` | long | No | User ID (*Kullanıcı Idsi*); its purpose is not explained |

- The table spells `UserName`; the SOAP sample spells `Username` (PDF p. 131). The WSDL decides.
- Exceptions to "every request": `DoReconciliationRequest` lists no `Header` at all (PDF p. 96). `GetReconciliationDetailRequest` lists `Header` typed as `ResponseHeader` and optional (PDF p. 97). `GetReconciliationInquiryRequest` marks it optional (PDF p. 98).

### `ResponseHeader` (PDF p. 23–24)

| Field | Type | Meaning |
| --- | --- | --- |
| `ResponseCode` | string | Return code (see [§5.1](#51-responsecode-pdf-p-100)) |
| `Message` | string | Return description |
| `Status` | smallint | Status of the operation. Success or failure must be decided from this value |

The reference section repeats the rule: `Status` states the outcome; `ResponseCode` and `Message` are informational and explain why (PDF p. 100).

---

## 3. Operations

(PDF p. 73–99)

### Operation index

The PDF documents 17 operations (sections 2.1–2.17).

| # | Operation | Purpose | Phase 2 | Source |
| --- | --- | --- | --- | --- |
| 2.1 | `CustomerInquiry` | Is a tax ID an e-Fatura taxpayer, and which mailboxes does it have | **Yes**: choose e-Fatura vs e-Arşiv | PDF p. 73–74 |
| 2.2 | `SendInvoices` | Send outgoing invoices as objects | **Yes** | PDF p. 74–76 |
| 2.3 | `SendInvoicesRaw` | Send outgoing invoices as UBL-TR | Alternative to 2.2 | PDF p. 76–78 |
| 2.4 | `GetInvoices` | Fetch incoming invoices as objects | No (incoming) | PDF p. 79–80 |
| 2.5 | `GetInvoicesRaw` | Fetch incoming invoices as UBL-TR | No (incoming) | PDF p. 80–82 |
| 2.6 | `InvoiceInquiry` | Status of a sent invoice or commercial reply | **Yes** | PDF p. 82–84 |
| 2.7 | `ReplyInvoices` | Accept or reject incoming commercial invoices | No | PDF p. 84–86 |
| 2.8 | `GetCustomers` | Bulk list of e-Fatura taxpayers and their aliases | Optional (cache) | PDF p. 87–88 |
| 2.9 | `DownloadInvoice` | Download an invoice as UBL-TR / Excel / HTML / PDF (base64) | **Yes** | PDF p. 88–89 |
| 2.10 | `PreviewInvoice` | Render invoice objects without issuing them | Useful | PDF p. 89–91 |
| 2.11 | `PreviewInvoiceRaw` | Render a UBL-TR invoice without issuing it | Only with 2.3 | PDF p. 91–92 |
| 2.12 | `CancelInvoice` | Cancel an e-Arşiv invoice | **Yes** | PDF p. 92–93 |
| 2.13 | `ApproveDraftInvoice` | Sign and approve a draft | If `IsDraft` is used | PDF p. 93–94 |
| 2.14 | `RepeatEArchiveSms` | Re-send an e-Arşiv notification SMS | If SMS is used | PDF p. 94–96 |
| 2.15 | `DoReconciliation` | End-of-day reconciliation (*gün sonu mutabakatı*) | Unclear | PDF p. 96 |
| 2.16 | `GetReconciliationDetail` | Reconciliation details | Unclear | PDF p. 97–98 |
| 2.17 | `GetReconciliationInquiry` | Query reconciliations | Unclear | PDF p. 98–99 |

### `ViewContentType` (PDF p. 79, 81, 89, 90, 91)

Used by `GetInvoices`, `GetInvoicesRaw`, `DownloadInvoice`, `PreviewInvoice` and `PreviewInvoiceRaw`. It is defined inline in each request, not as a reference table.

| Value | Format |
| --- | --- |
| 1 | UBL (UBL-TR) |
| 2 | EXCEL |
| 3 | HTML |
| 4 | PDF |

The revision history says "PDF-related additions were removed" (v1.1.6) and "PDF invoice retrieval was removed, so InvoiceMeta was removed" (v1.1.8) (PDF p. 7). The current tables still offer `4 = PDF`; the test service returns it ([§9.0](#90-settled-by-the-test-service)).

---

### 3.1 `CustomerInquiry` (PDF p. 73–74)

`public CustomerInquiryResponse CustomerInquiry(CustomerInquiryRequest request)`

Asks whether an institution is an e-Fatura taxpayer.

**Request** (PDF p. 73)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | Credentials |
| `IdentityNumbers` | String[] | Yes | List of institution tax IDs (*Kurum vergi kimlik numaraları*) |

**Response** (PDF p. 73)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | |
| `Customers` | Customer[] | A taxpayer can have several mailboxes; this lists them |

**`Customer`** (PDF p. 24)

| Field | Type | Meaning |
| --- | --- | --- |
| `ReceiverAliasses` | ReceiverAliasse[] | The institution's aliases; there can be several |
| `IdentityNumber` | string | Tax ID |
| `IsExists` | bool | Whether alias information exists |
| `CustomerCreatedOn` | Datetime | When the customer was created |

**`ReceiverAliasses`** (PDF p. 24): the institution's alias (URN) records.

| Field | Type | Meaning |
| --- | --- | --- |
| `Alias` | string | Alias definition (the value to put in `ReceiverAlias`) |
| `Name` | string | Alias name |
| `AliasCreatedOn` | Datetime | When the alias was created |

**Flow** (PDF p. 73–74)

| Case | Result |
| --- | --- |
| Valid tax ID with mailboxes | `0000` *İşlem başarılı* plus the mailbox list |
| Tax ID not in a valid format | "An appropriate error message"; no code given |
| Valid tax ID, no mailbox | "An appropriate error message"; no code given |
| Unexpected error | `0001` *SİSTEM HATASI* |

**Not specified:** the maximum number of `IdentityNumbers` per call; whether a TCKN (11 digits) is accepted; whether one unregistered number in a multi-number request fails the whole call or comes back with `IsExists = false`.

---

### 3.2 `SendInvoices` (PDF p. 74–76)

`public SendInvoicesResponse SendInvoices(SendInvoicesRequest request)`

Sends invoices **as objects**, without building UBL-TR. PayFlex splits them per receiver, seals them, wraps them in envelopes and sends them to GİB (PDF p. 74).

**Request** (PDF p. 74)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | Credentials |
| `AcceptanceDateTime` | DateTime | Yes | The ERP's send date for the invoices |
| `Invoices` | OutgoingInvoice[] | Yes | The invoices |

**`OutgoingInvoice`** (PDF p. 25–26): holds the UBL-TR values and PayFlex's system values separately.

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | OutgoingInvoiceHeader | System values ([§4.2](#42-outgoinginvoiceheader-pdf-p-2728)) |
| `Body` | InvoiceBody | Invoice content ([§4.5](#45-invoicebody-pdf-p-2834)) |

**Response** (PDF p. 74–75)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | Call-level result |
| `Items` | InvoiceResultItem[] | Per-invoice result |

The prose says "the response has no property besides `ResponseHeader`", yet the table lists `Items`. Trust the table and the WSDL.

**`InvoiceResultItem`** (PDF p. 25): per-invoice result.

| Field | Type | Meaning |
| --- | --- | --- |
| `TrackNumber` | string | The ERP's unique number for the invoice (echoed back) |
| `ResponseStatus` | İnt | Status of the invoice. The enum is not named; `ResponseStatus` (−2 / 0 / −1, [§5.2](#52-responsestatus-pdf-p-102)) is the likely one |
| `ResponseCode` | string | Result code for this invoice |
| `ResponseDescription` | string | Result description |
| `InvoiceNumber` | string | The UBL-TR `ID`; the value GİB accepts as the invoice number |
| `ReferenceNumber` | Long | PayFlex's unique number for the invoice |
| `ViewUrl` | String | URL for viewing the invoice, for companies that use PayFlex's portal module |

**Flow — e-Fatura** (PDF p. 75–76), example batch of 10 invoices:

| Case | Result |
| --- | --- |
| Expected | Parsed → validated → envelopes built in GİB's format → queued for GİB → `0000` |
| One receiver is not an e-Fatura receiver | The other 9 pass and are queued. The failing invoice's status gets the error code. The call still answers `0000` *İŞLEM BAŞARILI* |
| Invoice data missing | `0002` *FATURA BİLGİSİ EKSİK* |
| Unexpected error | `0001` *SİSTEM HATASI* |

**Flow — e-Arşiv** (PDF p. 76):

| Case | Result |
| --- | --- |
| Expected | Parsed → validated → **UBL-TR invoice built** → queued for the e-Arşiv report → `0000` |
| One invoice fails | Same as e-Fatura: the other 9 continue and the call answers `0000`. The PDF copies the e-Fatura wording ("receiver is not an e-Fatura receiver") here |
| Invoice data missing | `0002` *FATURA BİLGİSİ EKSİK* |
| Unexpected error | `0001` |

**Limits:** no batch size, payload size or rate limit is stated. The examples use 10 invoices.

---

### 3.3 `SendInvoicesRaw` (PDF p. 76–78)

`public SendInvoicesRawResponse SendInvoicesRaw(SendInvoicesRawRequest request)`

Sends invoices already in **UBL-TR**. PayFlex splits them per receiver, seals them, wraps them in envelopes and sends them to GİB.

**Request** (PDF p. 77)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | Credentials |
| `AcceptanceDateTime` | DateTime | Yes | The ERP's send date |
| `Invoices` | OutgoingInvoiceRaw[] | Yes | UBL-TR invoices plus their system values |

**`OutgoingInvoiceRaw`** (PDF p. 26)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | OutgoingInvoiceHeader | System values, the same object as in `SendInvoices` |
| `Body` | string | The invoice in UBL-TR. The annex says the invoice body is "the base64 string of the UBL-TR XML" (PDF p. 128, 132) |

**Response:** `Header` (ResponseHeader) and `Items` (InvoiceResultItem[]), as in `SendInvoices` (PDF p. 77).

**Flow** (PDF p. 77–78): the same as `SendInvoices`, except the missing-data case becomes `0002` *FATURA FORMATI MÜKELLEF İÇİN TANIMLI FORMAT DEĞİL*: the content is not in the format defined for this taxpayer. The revision history adds an `InvoiceFormatType` to `SendInvoicesRawRequest` and to the references, and an `InvoiceMetaData` to `OutgoingInvoiceRaw` (v1.1.5, PDF p. 6). v1.1.8 then removed `InvoiceMeta` "because PDF invoice retrieval was removed" (PDF p. 7). No current table lists either field, and there is no `InvoiceFormatType` reference table.

### `SendInvoices` or `SendInvoicesRaw`?

The PDF gives no recommendation. What it does document:

| | `SendInvoices` | `SendInvoicesRaw` |
| --- | --- | --- |
| Payload | Typed objects: `OutgoingInvoiceHeader` + `InvoiceBody` | `OutgoingInvoiceHeader` + UBL-TR string |
| Who builds UBL-TR | PayFlex ("UBL-TR formatında fatura oluşturulur", p. 76) | We do |
| Preview before issuing | `PreviewInvoice` takes the same objects (p. 90) | `PreviewInvoiceRaw` takes the UBL-TR string (p. 91) |
| e-Arşiv internet-sale data | `OnlineSaleInfo` DTO in the header, plus `AdditionalDocumentReference` entries ([§4.11](#411-e-arşiv-internet-sale-checklist)) | `AdditionalDocumentReference` entries in the UBL (examples p. 128–131) |
| Format failures | `0002` missing data | `0002` format not defined for the taxpayer; schema and schematron failures surface later as `EnvelopeStatus` 20 / 21 |
| Special tax base (*özel matrah*) | The field that carries the code is not documented ([§6.1](#61-special-tax-base--özel-matrah-pdf-p-9-102-122)) | We write the UBL `TaxCategory` ourselves |

**Our note:** start with `SendInvoices`. The object model is documented field by field, PayFlex owns UBL-TR 1.2 generation and GİB schematron compliance, and `PreviewInvoice` accepts the same objects. The one argument for `Raw` is özel matrah: if PayFlex confirms that the object model cannot express codes 805 / 808, `Raw` gives direct control of the UBL `TaxCategory`.

---

### 3.4 `GetInvoices` and 3.5 `GetInvoicesRaw` (PDF p. 79–82)

`public GetInvoicesResponse GetInvoices(GetInvoicesRequest request)` · `public GetInvoicesRawResponse GetInvoicesRaw(GetInvoicesRawRequest request)`

Fetch **incoming** invoices (bills the tenant receives), in pages. Not needed for Phase 2; listed for completeness. `GetInvoices` returns objects and `GetInvoicesRaw` returns UBL-TR.

**Request** (PDF p. 79, 81)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | Credentials |
| `AcceptanceDateTime` | DateTime | `GetInvoices`: No · `GetInvoicesRaw`: Yes | The ERP's fetch date. Its requirement was changed in 2018 (PDF p. 14) |
| `RequestNumber` | int | Yes | Unique per request. Send a new number for each new request; **when repeating a failed request, reuse the same number** |
| `MaxItemsToReturn` | int | Yes | How many invoices to return per call |
| `ViewContentType` | int | Yes | Rendering format: 1 UBL, 2 EXCEL, 3 HTML, 4 PDF |
| `InstitutionSourceCode` | int | No | Separates the institution's ERPs, so invoices are fetched with their ERP information |

**Response** (PDF p. 79–81)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | |
| `Invoices` | IncomingInvoice[] / IncomingInvoiceRaw[] | Header + Body (+ `ViewContent`) |
| `RemainedInvoiceCount` | int | How many invoices remain after this page |

**`IncomingInvoiceHeader`** (PDF p. 26–27): `ReferenceNumber` long (Yes), `SenderIdentityNumber` string (Yes), `SenderAlias` string (Yes), `ReceiverAlias` string (Yes), `OperationSourceCode` int (No; the source the invoice is transferred to), `ViewUrl` string (Yes), `ReceiveDateTime` Datetime (No), `HashValue` string (No). `IncomingInvoice` / `IncomingInvoiceRaw` carry `Header`, `Body` (InvoiceBody, or a UBL-TR string) and `ViewContent` string (PDF p. 26).

**Flow** (PDF p. 80, 82): `0000` with invoices; `0005` *GELEN POSTANIZDA FATURA YOK* when there is nothing new; `0001` on an unexpected error.

---

### 3.6 `InvoiceInquiry` (PDF p. 82–84)

`public InvoiceInquiryResponse InvoiceInquiry(InvoiceInquiryRequest request)`

Queries the status of invoices and commercial replies sent through the system. PayFlex and GİB are both asynchronous: an invoice is first reported to the ERP as *ALINDI* (received), then sent to GİB asynchronously, and the envelope's status keeps changing until it reaches the receiver. **An invoice is not considered successfully sent until the receiver's mailbox has sent back its receipt message** (PDF p. 82).

**Request** (PDF p. 83)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | Credentials |
| `ReferenceNumber` | long | Yes | PayFlex's unique number for the invoice (from `InvoiceResultItem.ReferenceNumber`) |
| `TrackNumber` | string | No | The invoice's tracking number. "Can be used **instead of** `ReferenceNumber`" |

`ReferenceNumber` is marked required and is a `long`, yet `TrackNumber` may replace it. The PDF does not say what to send in `ReferenceNumber` when querying by `TrackNumber`. **The live service asks for neither** — it wants a field the PDF does not list; see [§9.0](#90-settled-by-the-test-service).

**Response** (PDF p. 83)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | |
| `InvoiceNumber` | string | Number of the queried invoice |
| `IsCompleted` | bool | Whether the invoice's flow (sender – GİB – receiver) has finished. "When this field is 1, the flow has ended *başıyla*". The word is probably a typo for *başarıyla* ("successfully") |
| `InvoiceStatus` | int | Status of the invoice ([§5.3](#53-invoicestatustype-pdf-p-100)) |
| `InvoiceStatusDescription` | string | Status text |
| `EnvelopeStatus` | int | Status of the envelope holding the invoice ([§5.4](#54-envelopestatus-pdf-p-100101)) |
| `EnvelopeStatusDescription` | String | Envelope status text |
| `EmailStatus` | İnt | E-mail delivery status ([§5.5](#55-emailstatustype-pdf-p-103)) |
| `EmailAddress` | String | Address the e-mail status refers to |
| `EMailStatusDescription` | String | E-mail status text |
| `HashValue` | String | The invoice's unique hash value |
| `Notes` | String | Notes on the invoice |
| `IsCancelled` | bool | **e-Arşiv:** whether the invoice has been cancelled |

**Flow** (PDF p. 84): written in legacy terms (`RefProvision`, `InvoiceTrackNumber`; *Provision* was removed from the methods in v1.0.5, PDF p. 2). With no track number, the statuses of every invoice or reply in the request are returned; with one, that invoice's status. An unknown reference gets "an appropriate error message". This batch-style description does not match the single-invoice response above.

**Not specified:** a polling interval, a rate limit for inquiries, callbacks or webhooks (none exist in the PDF), and which `EnvelopeStatus` values are final.

---

### 3.7 `ReplyInvoices` (PDF p. 84–86)

`public ReplylInvoicesResponse ReplyInvoices(ReplylInvoicesRequest request)` (typos as printed)

Accepts or rejects **incoming** commercial invoices. Several replies can be sent in one call. Not needed for Phase 2.

| Request field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `AcceptanceDateTime` | DateTime | Yes | The ERP's request date |
| `Items` | ReplyInvoiceItem[] | Yes | `ReferenceNumber` long · `ReplyState` int (1 Accepted, 2 Rejected) · `ReplyDescription` string (PDF p. 24) |

**Response:** `Header` and `Items` : ProcessResultItem[] — `ReferenceNumber` long, `ResponseStatus` int, `ResponseCode` String, `ResponseDescription` String (PDF p. 25, 85). `ReplyInvoiceRawResultItem` has the same four fields but no operation uses it (PDF p. 25).

---

### 3.8 `GetCustomers` (PDF p. 87–88, 131–132)

`public GetCustomersResponse GetCustomers (GetCustomersRequest request)`

Fetches the e-Fatura taxpayer list in bulk.

**Request** (PDF p. 87)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `DisplayLength` | int | Only when paging | Page size ("mükellef sayısı" per request) |
| `DisplayStart` | int | Only when paging | Start index of the page |

Omit both fields to get the **whole** list; send both to page. The annex sample pages with `DisplayLength = 5000`, `DisplayStart = 0` (PDF p. 131–132).

**Response** (PDF p. 87)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | |
| `Customers` | Customer[] | Taxpayers and their mailboxes (same `Customer` as in [§3.1](#31-customerinquiry-pdf-p-7374)) |
| `RemainedCustomersCount` | int | Taxpayers remaining after this page |
| `TotalPagesCount` | int | Number of pages |

---

### 3.9 `DownloadInvoice` (PDF p. 88–89)

`public DownloadInvoiceResponse DonwloadInvoice (DownloadInvoiceRequest request)`. The method name is printed as `DonwloadInvoice`; the WSDL decides.

Downloads an invoice. "Content is fetched by `ReferenceNumber` or `TrackNumber`. Both are optional, but at least one must be filled" (PDF p. 88). The table below marks both `Evet`; the prose wins.

**Request** (PDF p. 88–89)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `ReferenceNumber` | long | One of the two | "The `ReferenceNumber` obtained with GetInvoice" |
| `TrackNumber` | string | One of the two | The value sent in the invoice header during `SendInvoice` |
| `ViewContentType` | int | Yes | 1 UBL-TR, 2 Excel, 3 Html, 4 PDF |

**Response** (PDF p. 89)

| Field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | |
| `ViewContent` | string | The invoice in the requested format, **base64** |

**Flow:** `0000` with the invoice, "an appropriate error message", or `0001` (PDF p. 89). The purpose line says "downloading invoices of **e-Fatura** taxpayers"; whether e-Arşiv invoices download the same way is not stated — they do ([§9.0](#90-settled-by-the-test-service)).

---

### 3.10 `PreviewInvoice` (PDF p. 89–91)

`public PreviewInvoice Response PreviewInvoice (PreviewInvoice Request request)` (spacing as printed)

Sends invoice data and returns its rendering, **without issuing it**.

| Request field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `Invoice` | InvoiceToPreview | Yes | `Header` : OutGoingInvoiceHeader (Yes) + `Body` : InvoiceBody (Yes) |
| `ViewContentType` | int | Yes | 1 UBL-TR, 2 Excel, 3 Html, 4 PDF |

**Response** (`InvoiceToPreviewResponse`): `Header`, plus `ViewContent` string (base64 in the requested format) (PDF p. 90).

---

### 3.11 `PreviewInvoiceRaw` (PDF p. 91–92)

`public PreviewInvoiceRawResponse PreviewInvoice Raw(PreviewInvoiceRaw Request request)` (as printed)

| Request field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `InvoiceNumber` | string | Yes | Invoice number |
| `ViewContentType` | int | Yes | 1 UBL-TR, 2 Excel, 3 Html, 4 PDF |
| `Content` | string | Yes | The UBL-TR invoice as a string |

**Response:** `Header`, plus `ViewContent` string (base64) (PDF p. 91).

---

### 3.12 `CancelInvoice` (PDF p. 92–93)

`public CancelInvoiceResponse CancelInvoice(CancelInvoiceResquest request)` (typo as printed)

Cancels an **e-Arşiv** invoice previously sent successfully. There is **no cancel operation for e-Fatura**.

**Request** (PDF p. 92)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `ReferenceNumber` | long | Yes if `TrackNumber` is not sent | PayFlex's unique number |
| `TrackNumber` | string | Yes if `ReferenceNumber` is not sent | The value sent in the invoice header |
| `CancellationTime` | DateTime | Yes | Cancellation time |

**Response:** `Header` only (PDF p. 92).

**Flow** (PDF p. 93)

| Case | Result |
| --- | --- |
| Found | Cancellation record created for the e-Arşiv invoice |
| Already cancelled | "A warning message is given"; no code is stated |
| Unexpected error | `0001` |

**Not specified:** any time window for cancellation, whether `CancellationTime` may be in the past or future, and whether cancelling notifies the buyer (e-mail or SMS). The cancelled state shows in `InvoiceInquiry.IsCancelled` (PDF p. 83).

---

### 3.13 `ApproveDraftInvoice` (PDF p. 93–94)

`public ApproveDraftInvoiceResponse ApproveDraftInvoice(ApproveDraftInvoiceResquest request)`

Signs and approves outgoing e-Fatura and e-Arşiv invoices sitting in drafts (sent with `IsDraft = true`). It also signs and approves draft replies to incoming e-Fatura invoices.

| Request field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `ReferenceNumber` | long | Yes if `TrackNumber` is not sent | |
| `TrackNumber` | string | Yes if `ReferenceNumber` is not sent | |

**Response:** `Header` only. **Flow:** approved; or a "draft e-Fatura / e-Arşiv not found" warning with no code; or `0001` (PDF p. 94).

---

### 3.14 `RepeatEArchiveSms` (PDF p. 94–96)

`public RepeatEArchiveSMSResponse RepeatEArchiveSms(RepeatEArchiveSMSRequest request);`

Re-sends the notification SMS of an e-Arşiv invoice that was already sent.

| Request field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Header` | RequestHeader | Yes | |
| `ReferenceNumber` | long | Yes if `TrackNumber` is not sent | |
| `TrackNumber` | string | Yes if `ReferenceNumber` is not sent | |
| `GsmNumber` | string | No | Mobile number, format `(+90)5_________`. If omitted, the previous number is used; if sent, the new number |
| `SmsBody` | string | No | SMS text, **limited to 160 characters**. If omitted, the previous text is sent |

**Response:** `Header` only. **Flow** (PDF p. 95–96): record not found → *"Girdiğiniz bilgiler hatalıdır"*; validation failures → *"Sms içeriği 160 karakter ile sınırlıdır!"* or *"Cep Telefonu formatı (+90)5_________ şeklinde olmalıdır."* No response codes are given for these messages.

---

### 3.15 `DoReconciliation` (PDF p. 96)

`public DoReconciliationResponse DoReconciliation(DoReconciliationRequest request)`. Performs end-of-day reconciliation of invoices.

| Request field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `ReconciliationDate` | Datetime | Yes | Reconciliation date |
| `ReconciliationStatus` | int | Yes | Reconciliation status; **values not listed** |

The request lists no `Header`. **Response:** `Header` only.

### 3.16 `GetReconciliationDetail` (PDF p. 97–98)

`public GetReconciliationDetailResponse GetReconciliationDetail(GetReconciliationDetailRequest request)`

| Request field | Type | Req. |
| --- | --- | --- |
| `ReconciliationDate` | Datetime | Yes |
| `Header` | ResponseHeader (sic) | No |

| Response field | Type | Meaning |
| --- | --- | --- |
| `Header` | ResponseHeader | |
| `RecivedInvoiceNumbers` | List&lt;string&gt; | Received invoice numbers (spelling as printed) |
| `RepliedInvoiceNumbers` | List&lt;string&gt; | Replied invoice numbers |
| `DeliveredInvoiceNumbers` | List&lt;string&gt; | Delivered invoice numbers |
| `ReconciliationDetail` | List&lt;ReconciliationDeliveryDetail&gt; | `RequestNumber` string, `Count` string. Neither has a description (PDF p. 72) |

### 3.17 `GetReconciliationInquiry` (PDF p. 98–99)

`public ReconciliationInquiryResponse ReconciliationInquiry(ReconciliationInquiryRequest request)`. The heading says `GetReconciliationInquiry` but the signature says `ReconciliationInquiry`; the revision history says `ReconciliationInquiry` (PDF p. 15). The WSDL decides.

| Field (request and response list the same) | Type | Req. |
| --- | --- | --- |
| `Header` | RequestHeader (in both, sic) | No |
| `ReconciliationDate` | Datetime | Yes |
| `SentInvoiceCount` | İnt | No |
| `SentInvoiceReplyCount`, `ReceivedInvoiceCount`, `ArchieveInvoiceCount` | *not given* | *not given* |

Code `0009` *Mutabakat bilgisi hazır değil.* ("reconciliation information not ready") carries `Status −2` (Retry) (PDF p. 100).

---

## 4. The Invoice Payload

(PDF p. 25–72)

### 4.1 Object map

```text
SendInvoicesRequest                                  (PDF p. 74)
├─ Header : RequestHeader                            (PDF p. 23)
├─ AcceptanceDateTime : DateTime
└─ Invoices : OutgoingInvoice[]                      (PDF p. 25)
   ├─ Header : OutgoingInvoiceHeader    ← PayFlex system values   (PDF p. 27–28)
   │  ├─ OnlineSaleInfo : OnlineSaleInfoDTO                        (PDF p. 50)
   │  │  └─ ShippingInfo : OnlineSaleShippingInfoDTO               (PDF p. 50–51)
   │  ├─ PaymentRecorderInfoDTO : PaymentRecorderInfoDTO           (PDF p. 51)
   │  └─ SmsConfigurationInfo                                      (PDF p. 70–71)
   └─ Body : InvoiceBody                ← UBL-TR content          (PDF p. 28–34)
      ├─ AccountingSupplierParty : SupplierParty → Party           (PDF p. 51, 37)
      ├─ AccountingCustomerParty : CustomerParty → Party           (PDF p. 51–52)
      ├─ AdditionalDocumentReference : DocumentReference[]         (PDF p. 35–36)
      ├─ OrderReference                                            (PDF p. 35)
      ├─ PaymentMeans[]                                            (PDF p. 42)
      ├─ InvoiceLine[] → Item, Price, TaxTotal → TaxSubtotal[]     (PDF p. 44–48)
      ├─ TaxTotal[] → TaxSubtotal[]                                (PDF p. 47–48)
      └─ LegalMonetaryTotal : MonetaryTotal                        (PDF p. 48–49)
```

### 4.2 `OutgoingInvoiceHeader` (PDF p. 27–28)

System values PayFlex needs for an outgoing invoice. Values that do not exist in UBL were moved here from `InvoiceBody` in v1.1.8 (PDF p. 7).

| Field | Type | Req. | e-F | e-A | Meaning |
| --- | --- | --- | --- | --- | --- |
| `TrackNumber` | string | Yes | + | + | The ERP's unique number for the invoice, added "so ERPs can use their own unique numbers when sending" |
| `ReceiverIdentityNumber` | String | Yes | + | + | Buyer's tax ID (*Alıcı vergi kimlik numarası*) |
| `ReceiverAlias` | string | Yes | + | − | The receiver's alias for the transaction, i.e. the receiver's mailbox (*posta kutusu*) |
| `SenderAlias` | string | Yes | + | + | The sender's alias for the transaction |
| `OperationSourceCode` | int | No | + | + | The source the invoice originated from. Values are not listed |
| `InvoiceNumberPrefix` | string | Yes | + | + (e-A: *Fatura numarası sistem tarafından üretilmeyecekse zorunludur*, "required if the invoice number will not be generated by the system") | First three characters of the invoice number (UBL-TR `ID`); for `INN2013000000008` the prefix is `INN`. A company may use several prefixes. v1.0.8: if sent empty, the first defined prefix is used (PDF p. 4) |
| `IsOverrideWithRetry` | Boolean | No | + | + | Re-send an **already-sent** invoice with the same `TrackNumber` and `InvoiceNumber` but new details. Takes effect only when `true` |
| `IsDraft` | Boolean | Yes | + | + | The invoice lands in drafts (then `ApproveDraftInvoice`) |
| `InvoiceSendType` | int | Yes | − | + | Delivery method, e-mail or paper ([§5.9](#59-invoicesendtype-pdf-p-102)) |
| `InvoiceLabels` | string[] | No | − | − | No description |
| `InvoiceMembershipType` | İnt | Yes | + | + | e-Fatura or e-Arşiv ([§1](#1-what-payflex-is-and-the-two-invoice-kinds)) |
| `InvoiceSaleType` | İnt? | Yes | − | + | e-Arşiv sale type: *Normal Satış* (1), *İnternet Satış* (2) |
| `OnlineSaleInfo` | OnlineSaleInfoDTO | No; **required when `InvoiceSaleType` is OnlineSale** | + | + | Online-sale details ([§4.4](#44-onlinesaleinfodto-onlinesaleshippinginfodto-paymentrecorderinfodto-pdf-p-5051)) |
| `PaymentRecorderInfoDTO` | PaymentRecorderInfoDTO | No | − | − | Receipt (*fiş*) details of a cash-register sale |
| `IsWayBill` | Boolean | Yes | + | + | Whether the invoice replaces a waybill (*irsaliye yerine geçer*) |
| `ExternalDepartmentId` | String | No | − | − | External department code |
| `InvoiceTypeCode` | int | Yes | + | + | Invoice type ([§5.8](#58-invoicetype-pdf-p-102)) |
| `InvoiceMailList` | String[] | No | + | + | Recipient e-mail addresses |
| `SmsConfigurationInfo` | SmsConfigurationInfo | No | − | + | SMS settings ([§4.3](#43-smsconfigurationinfo-pdf-p-7071)) |

Notes:

- The PDF swaps the *Açıklama* and *Tipi* columns for `OnlineSaleInfo` and `PaymentRecorderInfoDTO`. The table above puts them right.
- `ViewUrl` was added to this object in v1.0.8 (PDF p. 4) but is not in the current table. It is returned in `InvoiceResultItem`.
- `InvoiceTypeCode` exists both here and in `InvoiceBody`.

### 4.3 `SmsConfigurationInfo` (PDF p. 70–71)

SMS delivery for e-Arşiv, added in v1.2.x (12.02.2019, PDF p. 14).

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `GsmNumber` | String | Yes if `IsSentWithSms` is `true` | Mobile number, format `(+90)5_________` |
| `IsSentWithSms` | bool | No | Whether to send an SMS |
| `SmsBody` | String | Yes if `IsSentWithSms` is `true` | SMS text. The 160-character limit is stated only for `RepeatEArchiveSms` (PDF p. 95) |
| `JobId` | String | Yes if `IsSentWithSms` is `true` | "An institution-specific Id to be used in the web services provided by **SmartMessage (ODC)**" |

### 4.4 `OnlineSaleInfoDTO`, `OnlineSaleShippingInfoDTO`, `PaymentRecorderInfoDTO` (PDF p. 50–51)

**`OnlineSaleInfoDTO`** (PDF p. 50): fields used in online sales.

| Field | Type | Req. | e-F | e-A | Meaning |
| --- | --- | --- | --- | --- | --- |
| `WebAddress` | String | Yes | − | + | Web address of the online sale |
| `PaymentAgent` | String | No | − | + | Payment intermediary |
| `PaymentType` | String | Yes | − | + | One of `KREDIKARTI/BANKAKARTI`, `EFT/HAVALE`, `KAPIDAODEME`, `ODEMEARACISI`, `DIGER` |
| `PaymentDate` | DateTime | Yes | − | + | Payment date |
| `OtherExplanations` | String | No; required if `PaymentType` is `DIGER` | − | + | Other explanations |
| `ShippingInfo` | OnlineSaleShippingInfoDTO | No | − | + | Carrier details |

**`OnlineSaleShippingInfoDTO`** (PDF p. 50–51): carrier details.

| Field | Type | Req. | e-F | e-A | Meaning |
| --- | --- | --- | --- | --- | --- |
| `ShippingDate` | DateTime | No ("tarih seçimi ekrandan", i.e. picked on screen) | − | + | Shipping date |
| `AgentType` | İnt | Yes | − | + | Carrier type: *Gerçek* (1, real person), *Tüzel* (2, legal entity) |
| `AgentName` | String | No; required if there is cargo info | − | + | Carrier name: first name for a real person, title (*ünvan*) for a legal entity |
| `AgentSurName` | String | No; required if the carrier is a real person and there is cargo info | − | + | Carrier surname |
| `AgentIdentification` | String | No; required if there is cargo info | − | + | Carrier VKN. The non-DTO twin says VKN for a legal entity and TCKN for a real person (PDF p. 53) |

**`PaymentRecorderInfoDTO`** (PDF p. 51): receipt details of an ÖKC (cash-register) sale.

| Field | Type | Req. | e-F | e-A |
| --- | --- | --- | --- | --- |
| `SerialNumber` (device serial number) | String | Yes | − | + |
| `ZNo` | String | Yes | − | + |
| `SlipNo` (receipt number) | String | Yes | − | + |
| `SlipDate` | DateTime | Yes | − | + |
| `ReceiptType` (Ref `InfoReceiptType`, [§5.15](#515-inforeceipttype-pdf-p-103)) | int | Yes | − | + |

### 4.5 `InvoiceBody` (PDF p. 28–34)

All UBL-TR content. **Every field is marked `+` for both e-Fatura and e-Arşiv.**

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `ProfileID` | int | Yes | Scenario ([§5.7](#57-scenariotype-pdf-p-102)) |
| `ID` | string | No | Invoice number. Can be created by the ERP **or** by PayFlex, "decided by the definitions between the ERP and PayFlex" |
| `CopyIndicator` | bool | Yes | Original `false`, copy (*suret*) `true` |
| `UUID` | GUID | No | ETTN, the invoice's universal unique ID. **PayFlex generates it if the ERP does not send one** |
| `IssueDateTime` | DateTime | Yes | Issue date |
| `InvoiceTypeCode` | int | Yes | Invoice type ([§5.8](#58-invoicetype-pdf-p-102)) |
| `Notes` | String[] | No | General notes; repeatable |
| `DocumentCurrencyCode` | string | Yes | Invoice currency, e.g. `TRY` |
| `TaxCurrencyCode` | string | No | Currency for the taxes, if different from the document currency |
| `PricingCurrencyCode` | string | No | Currency for the prices, if different |
| `PaymentCurrencyCode` | string | No | Currency for the payment, if different |
| `PaymentAlternativeCurrencyCode` | string | No | An alternative currency for the payable amount |
| `InvoicePeriod` | Period | No | Invoice period ([§4.10](#410-references-payment-period-exchange-rate-pdf-p-3437-4244-69)) |
| `OrderReference` | OrderReference | No | Order details and order document ([§4.10](#410-references-payment-period-exchange-rate-pdf-p-3437-4244-69)) |
| `DespatchDocumentReference` | DocumentReference[] | No | Waybill (*irsaliye*) references; several allowed |
| `ReceiptDocumentReference` | DocumentReference[] | No | Receipt (*alındı*) references |
| `AdditionalDocumentReference` | DocumentReference[] | No | Additional documents. **Carries the e-Arşiv internet-sale entries** ([§4.11](#411-e-arşiv-internet-sale-checklist)) |
| `AccountingSupplierParty` | SupplierParty | Yes | Seller |
| `AccountingCustomerParty` | CustomerParty | Yes | Buyer |
| `PaymentMeans` | PaymentMeans[] | No | Payment method |
| `PaymentTerms` | PaymentTerms | No | Payment terms and late-payment penalties |
| `AllowanceCharges` | AllowanceCharge[] | No | Invoice-level discounts or charges |
| `TaxExchangeRate` | ExchangeRate | No | FX rate for taxes |
| `PricingExchangeRate` | ExchangeRate | No | FX rate for pricing |
| `PaymentExchangeRate` | ExchangeRate | No | FX rate for payment |
| `PaymentAlternativeExchangeRate` | ExchangeRate | No | FX rate for the alternative payment currency |
| `TaxTotal` | TaxTotal[] | **Yes** | Taxes and other legal obligations |
| `LegalMonetaryTotal` | MonetaryTotal | **Yes** | Invoice totals |
| `InvoiceLine` | InvoiceLine[] | **Yes** | Goods and service lines |
| `BuyerCustomerParty` | Party | No | The party receiving the goods, if different from the buyer |
| `AccountingCost` | String | No | A further invoice-type split of the taxpayer's own (SGK uses fixed values, PDF p. 128) |
| `BillingReference` | BillingReference[] | No | Related invoice documents (e.g. the returned invoice) |
| `OriginatorDocumentReference` | DocumentReference[] | No | Documents the invoice is based on |
| `ContractDocumentReference` | DocumentReference[] | No | Contract documents |
| `TaxRepresentativeParty` | Party | No | Party responsible for the tax affairs |
| `SellerSupplierParty` | Party | No | The party supplying the goods, if different from the issuer |
| `Delivery` | Delivery[] | No | Shipping, transport and dispatch |
| `AllowanceCharge` | AllowanceCharge[] | No | "Used for discounts or charges on the whole invoice". A duplicate of `AllowanceCharges`: v1.2.3 renamed `AllowanceCharge` to `AllowanceCharges` (PDF p. 12), yet the table still lists both |
| `WithholdingTaxTotals` | TaxTotal[] | No | Withholding (*tevkifat*) details ([§6.3](#63-withholding--tevkifat-pdf-p-9-34-45-102-115-123124)) |

### 4.6 Parties (PDF p. 37–42, 50–52, 54–55)

**`SupplierParty` / `CustomerParty`** (PDF p. 51–52): each wraps one `Party` (required).

**`Party`** (PDF p. 37–38). All fields are `+` / `+`.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `WebsiteURI` | string | No | The party's website |
| `PartyName` | string | Yes if a legal entity | Institution name |
| `PostalAddress` | Address | Yes | At least one address |
| `PartyTax` | string | No | Tax office name (*vergi dairesi*) when a VKN is given |
| `Contact` | Contact | No | Contact details |
| `Person` | Person | No | Used when the party is an individual |
| `AgentParty` | AgentParty | No | Branch (*şube*) details |
| `PartyIdentifications` | PartyIdentification[] | **Yes** | At least one entry. **An individual's first entry is the TCKN; a legal entity's is the VKN** |
| `PartyLegalEntity` | PartyLegalEntity[] | No | Other registrations and registry numbers |
| `IndustryClassificationCode` | String | No | NACE code |
| `EndpointID` | String | Yes for export invoices | Customs exit gate number |

**`PartyIdentification`** (PDF p. 50): a TCKN is mandatory for an individual and a VKN for a legal entity; other identifiers can be added.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `SchemeID` | string | Yes | Key; Ref PartyIdentification codes ([§5.18](#518-partyidentification-schemes-pdf-p-122123)) |
| `Value` | string | Yes | The number. The description also says "the values `TCKN` or `VKN` must be entered", which reads like a note about `SchemeID` |

**`Address`** (PDF p. 40–41). All fields are `+` / `+`.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Country` | Country | Yes | `Name` (Yes) + `IdentificationCode` (No, ISO 3166-1 alpha-2) (PDF p. 42) |
| `CityName` | String | Yes | Province (*il*) |
| `CitySubdivisionName` | String | Yes | District / quarter (*ilçe/semt/mahalle*) |
| `ID` | String | No | Official address number |
| `Room` | String | No | Inner door number |
| `StreetName` | String | No | Square, boulevard, street |
| `BuildingName` | String | No | Building or block name |
| `BuildingNumber` | String | No | Outer door number |
| `PostalZone` | String | No | Postal code |
| `Region` | String | No | Town, village, locality |
| `District` | String | No | Neighbourhood (*mahalle*) name |
| `BlockName` | String | No | Block name |
| `Postbox` | String | No | Described as "block name" (copy error in the PDF) |

**`Contact`** (PDF p. 41): `Telephone`, `Telefax`, `ElectronicMail`, `OtherCommunication`, `Note`, all String and optional. **`ElectronicMail` becomes required when e-mail delivery is chosen.**

**`Person`** (PDF p. 41–42): `FirstName` (Yes), `FamilyName` (Yes), `Title`, `MiddleName`, `NameSuffix`, `NationalityID`, `IdentityDocumentReference` : DocumentReference (e.g. passport), `FinancialAccount`.

**`AgentParty`** and **`HeadParty`** (PDF p. 38–40): cut-down `Party` variants (branch and head office) with `WebsiteURI`, `PartyName`, `PostalAddress` (Yes), `PartyTax`, `IndustryClassificationCode`, `Contact`, `Person`, `PartyIdentifications` (Yes), and, on `HeadParty`, `AgentParty`.

**`PartyLegalEntity`** (PDF p. 54–55): `RegistrationName`, `CompanyID`, `RegistrationDate`, `SolePrioprietorshipIndicator` (bool), `CorporateStockAmount` (Amount), `FullyPaidSharesIndicator` (bool), `CorporateRegistrationScheme` (`ID`, `Name`, `JurisdictionRegionAddress`), `HeadParty`. All optional.

### 4.7 Lines (PDF p. 43–47, 49)

**`InvoiceLine`** (PDF p. 44–45). All fields are `+` / `+`.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `Notes` | string[] | No | Line notes (plural) |
| `Note` | string[] | No | Line note (singular). v1.2.3 renamed `Note` to `Notes` (PDF p. 12), yet both are listed |
| `InvoicedQuantityUnitCode` | String | **Yes** | Unit code ([§5.19](#519-units--ölçü-birimleri-pdf-p-124126)); UNECE list |
| `InvoicedQuantityValue` | Decimal | **Yes** | Quantity |
| `LineExtensionAmount` | Amount | **Yes** | Quantity × unit price |
| `AllowanceCharges` | AllowanceCharge[] | No | Line discounts or charges |
| `TaxTotal` | TaxTotal | No | Line taxes. "Where no tax amount can be entered, **an exemption reason must be entered**. At least one value must be entered in this list" |
| `Item` | Item | **Yes** | Goods or service |
| `Price` | Amount | **Yes** | Unit price |
| `OrderLineReference` | OrderLineReference[] | No | Links to lines of the related order |
| `ReceiptLineReference` | LineReference[] | No | Links to lines of the related receipt |
| `DespatchLineReference` | LineReference[] | No | Links to lines of the related waybill |
| `Delivery` | Delivery[] | No | Line-level delivery |
| `WithholdingTaxTotals` | TaxTotal[] | No | Line-level withholding |
| `SubInvoiceLine` | SubInvoiceLine[] | No | "If the product needs an **additional unit code**, use this element's `InvoicedQuantity` (leave its other optional elements empty)" |

The object table lists no line `ID`, although the UBL example carries `<cbc:ID>1</cbc:ID>` (PDF p. 113). `SubInvoiceLine` (PDF p. 45–46) repeats the `InvoiceLine` fields.

**`Item`** (PDF p. 46–47)

| Field | Type | Req. | e-F | e-A | Meaning |
| --- | --- | --- | --- | --- | --- |
| `Description` | String | No | + | + | Free-text description |
| `Name` | String | **Yes** | + | + | Product name |
| `BrandName` | String | No | + | + | Brand |
| `ModelName` | String | No | + | + | Model |
| `BuyersItemIdentification` | String | No | + | + | Buyer's product ID |
| `SellersItemIdentification` | String | No | + | + | Seller's product ID |
| `ManufacturersItemIdentification` | String | No | + | + | Manufacturer's product ID |
| `CommodityClassificationCodes` | String[] | No | + | + | Commodity classification |
| `AdditionalItemIdentificationCodes` | String[] | No | + | + | Other classifications |
| `CommodityClassification` | CommodityClassification[] | No | − | − | CPA / GTİP code, for public-sector (*Kamu*) invoices (PDF p. 71, 134) |
| `OriginCountry` | OriginCountry | No | − | − | Origin; `IdentificationCode` + `Name` (PDF p. 72) |

**`Amount`** (PDF p. 49): `Value` Decimal (Yes), `CurrencyCode` String (Yes). Every money field in the model is an `Amount`.

**`AllowanceCharge`** (PDF p. 43)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `ChargeIndicator` | bool | Yes | Discount `false`, charge `true` |
| `AllowanceChargeReason` | String | No | Reason |
| `MultiplierFactorNumeric` | decimal | No | Rate |
| `Amount` | Amount | Yes | Amount |
| `BaseAmount` | Amount | No | Amount the rate applies to |
| `SequenceNumeric` | decimal | No | Sequence number |
| `PerUnitAmount` | Amount | No | Per-unit discount or charge |

### 4.8 Taxes — `TaxTotal` and `TaxSubtotal` (PDF p. 47–48)

`TaxTotal` is used in two places (PDF p. 47):

1. **`Invoice/TaxTotal`** is mandatory. `TaxAmount` holds the total tax. `TaxSubtotal` holds one entry per tax type, and one per rate within a tax type.
2. **`Invoice/InvoiceLine/TaxTotal`** is optional and holds line-level tax.

| `TaxTotal` field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `TaxAmount` | Amount | Yes | Total tax |
| `TaxSubtotal` | TaxSubtotal[] | Yes | Breakdown |

**`TaxSubtotal`** (PDF p. 47–48). All fields are `+` / `+`.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `TaxableAmount` | Amount | No | The amount the tax is calculated on (**matrah**) |
| `TaxAmount` | Amount | Yes | Tax amount |
| `CalculationSequenceNumeric` | decimal | No | Order of calculation when several taxes apply |
| `TransactionCurrencyTaxAmount` | Amount | No | Total tax in the document currency |
| `Percent` | decimal | No | Tax rate |
| `BaseUnitMeasure` | string | No | Tariff when the tax is measured by quantity (kg, metre …) |
| `BaseUnitMeasureCode` | string | No | Its type |
| `PerUnitAmount` | Amount | No | Tariff when the tax is measured by an amount (e.g. retail price) |
| `TaxCategoryExemptionReason` | string | No | Exemption reason, **free text** |
| `TaxCategorySchemeName` | string | **Yes** | Tax name, e.g. "Katma Değer Vergisi" |
| `TaxCategorySchemeCode` | string | **Yes** | Tax code, e.g. `0015` ([§5.17](#517-taxscheme-pdf-p-115116)) |
| `TaxCategoryExemptionReasonCode` | string | No | Exemption reason, **coded** |

### 4.9 Totals — `MonetaryTotal` (PDF p. 48–49)

`InvoiceBody.LegalMonetaryTotal` is of type `MonetaryTotal`.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `LineExtensionAmount` | Amount | Yes | Sum of quantity × unit price over the lines |
| `TaxExclusiveAmount` | Amount | Yes | Total excluding taxes, including discounts and charges (the tax base) |
| `TaxInclusiveAmount` | Amount | Yes | Total including taxes, discounts and charges |
| `AllowanceTotalAmount` | Amount | No | Total discount |
| `ChargeTotalAmount` | Amount | No | Total charge |
| `PayableRoundingAmount` | Amount | No | Rounding |
| `PayableAmount` | Amount | Yes | Amount payable |

### 4.10 References, payment, period, exchange rate (PDF p. 34–37, 42–44, 69)

**`OrderReference`** (PDF p. 35). This is where the ikas order number can go.

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `ID` | string | Yes | Order number |
| `SalesOrderID` | string | No | Seller's order number |
| `IssueDate` | DateTime | Yes | Order date |
| `OrderTypeCode` | string | No | Order type |
| `DocumentReference` | DocumentReference[] | No | Attached documents |

**`DocumentReference`** (PDF p. 35–36)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `ID` | string | Yes | Number of the referenced or attached document |
| `IssueDate` | DateTime | Yes | Its date. The OnlineSale examples send it as `xsi:nil` (PDF p. 128) |
| `DocumentType` | string | No | e.g. `XSLT`, `REKLAM`, `PROFORMA`, `GÖRÜŞME DETAYI` |
| `DocumentDescription` | String[] | No | Free text |
| `ValidityPeriod` | Period | No | Validity period |
| `IssuerParty` | Party | No | Issuer of the document |
| `DocumentTypeCode` | string | *not given* | Type code, e.g. `OnlineSale` |
| `Attachment` | Attachment | No | Embedded or linked document |

**`Attachment`** (PDF p. 37): `ExternalReference` (URI), `FileName`, `MimeCode` (required when `EmbeddedDocumentBinaryObject` is filled), `EmbeddedDocumentBinaryObject` (base64).

**`BillingReference`** (PDF p. 69): `InvoiceDocumentReference` (earlier related invoice, **e.g. the invoice being returned**), `SelfBilledInvoiceDocumentReference`, `CreditNoteDocumentReference`, `DebitNoteDocumentReference`, `ReminderDocumentReference` (all DocumentReference), `BillingReferenceLine[]` (`ID` Yes, `Amount`, `AllowanceCharge[]`; PDF p. 69–70), `AdditionalDocumentReference`. All optional.

**`PaymentMeans`** (PDF p. 42)

| Field | Type | Req. | Meaning |
| --- | --- | --- | --- |
| `PaymentMeansCode` | string | Yes | UN/EDIFACT 4461 payment means code; the list is not reproduced in the PDF |
| `PaymentDueDate` | DateTime | No | Due date |
| `PaymentChannelCode` | string | No | Payment channel |
| `InstructionNote` | string | No | Free text |
| `PayeeFinancialAccount` | FinancialAccount | No | Account to be paid into |
| `PayerFinancialAccount` | FinancialAccount | No | Payer's account |

**`FinancialAccount`** (PDF p. 42–43): `ID` (Yes, account number), `CurrencyCode`, `PaymentNote`, `FinancialInstitutionBranch` : Branch (`Name`, `FinancialInstitution`; PDF p. 55).

**`PaymentTerms`** (PDF p. 43): `Note`, `PenaltySurchargePercent`, `Amount`, `PenaltyAmount`, `PaymentDueDate`, `SettlementPeriod`. All optional.

**`Period`** (PDF p. 34–35): use `StartDate`/`EndDate` (Date) or `StartDateTime`/`EndDateTime` for a date range, or `DurationMeasureCode` (`ANN` year, `MON` month, `DAY`, `HUR` hour) + `DurationMeasureValue` for a duration. Also has `Description`. All optional.

**`ExchangeRate`** (PDF p. 44): `SourceCurrencyCode` (Yes), `TargetCurrencyCode` (Yes), `CalculationRate` decimal (Yes), `Date` (No).

### 4.11 e-Arşiv internet-sale checklist

(PDF p. 27–28, 36, 41, 50–51, 128–131)

Everything the PDF ties to an e-Arşiv internet sale (*İnternet Satışı*), in one place:

| Where | Field | Required? | Source |
| --- | --- | --- | --- |
| `OutgoingInvoiceHeader` | `InvoiceMembershipType = 2` (EArchiveType) | Yes | PDF p. 28, 103 |
| `OutgoingInvoiceHeader` | `InvoiceSaleType = 2` (OnlineOrder, *İnternet Satışı*) | Yes for e-Arşiv | PDF p. 28, 103 |
| `OutgoingInvoiceHeader` | `OnlineSaleInfo` | Required when the sale type is OnlineSale | PDF p. 28 |
| `OnlineSaleInfo` | `WebAddress` | **Yes** | PDF p. 50 |
| `OnlineSaleInfo` | `PaymentType` | **Yes** | PDF p. 50 |
| `OnlineSaleInfo` | `PaymentDate` | **Yes** | PDF p. 50 |
| `OnlineSaleInfo` | `OtherExplanations` | If `PaymentType` is `DIGER` | PDF p. 50 |
| `OnlineSaleInfo` | `PaymentAgent` | No; the intermediary's name when payment goes through one | PDF p. 36, 50 |
| `OnlineSaleInfo.ShippingInfo` | `AgentType` | Yes, when `ShippingInfo` is sent | PDF p. 51 |
| `OnlineSaleInfo.ShippingInfo` | `AgentName` | If there is cargo info | PDF p. 51 |
| `OnlineSaleInfo.ShippingInfo` | `AgentSurName` | If the carrier is a real person and there is cargo info | PDF p. 51 |
| `OnlineSaleInfo.ShippingInfo` | `AgentIdentification` | If there is cargo info | PDF p. 51 |
| `OnlineSaleInfo.ShippingInfo` | `ShippingDate` | No | PDF p. 50 |
| `OutgoingInvoiceHeader` | `InvoiceSendType` (1 e-mail / 2 paper) | Yes for e-Arşiv | PDF p. 28 |
| Buyer `Party.Contact` | `ElectronicMail` | If e-mail delivery is chosen | PDF p. 41 |
| `OutgoingInvoiceHeader` | `IsWayBill` | Yes (every invoice) | PDF p. 28 |
| `InvoiceBody` | `AdditionalDocumentReference` OnlineSale entries | See the next table | PDF p. 36 |
| `OutgoingInvoiceHeader` | `SmsConfigurationInfo` | No | PDF p. 28, 70 |

**`AdditionalDocumentReference` entries for internet sales** (PDF p. 36). Internet-sale and new-generation cash-register (ÖKC) details are kept 1-n as `AdditionalDocumentReference` entries.

| Alan Adı | DocumentTypeCode | ID (`schemeID`) | Zorunluluk |
| --- | --- | --- | --- |
| Web Adresi | OnlineSale | Web Adresi | Required |
| Ödeme Tarihi | OnlineSale | Ödeme Tarihi | Required |
| Ödeme Şekli | OnlineSale | Ödeme Şekli | Required |
| Diğer Ödeme Şekli | OnlineSale | Diğer Ödeme Şekli | If Ödeme Şekli is `DIGER` |
| Gönderiyi Taşıyan VKN | OnlineSale | Gönderiyi Taşıyan VKN | If there is cargo info and a legal entity carries it |
| Gönderiyi Taşıyan Ünvan | OnlineSale | Gönderiyi Taşıyan Ünvan | If there is cargo info and a legal entity carries it |
| Gönderiyi Taşıyan TCKN | OnlineSale | Gönderiyi Taşıyan TCKN | If there is cargo info and a real person carries it |
| Gönderiyi Taşıyan Ad Soyad | OnlineSale | Gönderiyi Taşıyan Ad Soyad | If there is cargo info and a real person carries it |
| Gönderim Tarihi | OnlineSale | Gönderim Tarihi | "Kargolama Tarihi" (shipping date); no requirement stated |
| Ödeme Aracısı | OnlineSale | Ödeme Aracısı | The intermediary's name, if payment goes through one |

Worked example (PDF p. 128). The label goes in `schemeID`, the value is the element text, and `IssueDate` is nil:

```xml
<cac:AdditionalDocumentReference>
  <cbc:ID schemeID="Web Adresi">http://webadres.com</cbc:ID>
  <cbc:IssueDate xsi:nil="true" />
  <cbc:DocumentTypeCode>OnlineSale</cbc:DocumentTypeCode>
</cac:AdditionalDocumentReference>
```

Observations on the examples (PDF p. 128–131):

- Dates inside `ID` are written `29-09-2014`, i.e. `dd-MM-yyyy`.
- The example's Ödeme Şekli value is `BANKA KARTI/KREDİ KARTI`, while `OnlineSaleInfoDTO.PaymentType` lists `KREDIKARTI/BANKAKARTI`.
- For `DIGER`, an extra entry is added: `<cbc:ID schemeID="Diğer Ödeme Şekli">DIGER</cbc:ID>` (PDF p. 130–131).
- The PDF does not say whether `SendInvoices` generates these entries from `OnlineSaleInfo` or whether both must be sent. `OnlineSaleInfo` alone is enough ([§9.0](#90-settled-by-the-test-service)).

### 4.12 ÖKC (cash-register) sales (PDF p. 37, 104–105, 130)

Only relevant if an order was also rung up on a new-generation cash register (*Yeni Nesil Ödeme Kaydedici Cihaz*). Sales made through a cash register under e-Fatura or e-Arşiv must carry the ÖKC date, time, receipt number, Z number and device serial number (PDF p. 104). The PDF shows two different mechanisms:

- **Current (VUK 433, PDF p. 105):** an entry under `BillingReference/AdditionalDocumentReference` with `ID` = receipt number, `IssueDate` = receipt date, `DocumentTypeCode` = `OKCBF`, `DocumentType` = `OKCBilgiFisi`, and `DocumentDescription` = receipt type (`AVANS`, `YEMEK_FIS`, `E-FATURA`, `E-FATURA_IRSALIYE`, `E-ARSIV`, `E-ARSIV_IRSALIYE`, `FATURA`, `OTOPARK`, `FATURA_TAHSILAT`, `FATURA_TAHSILAT_KOMISYONLU` for Raw; "the `InvoiceReceiptType` codes" for `SendInvoices`). `Attachment/ExternalReference/URI` = Z report number, `ValidityPeriod/StartDate` and `StartTime` = receipt date and time when the invoice replaces a waybill, `IssuerParty/EndpointID` = ÖKC serial number.
- **Older example (PDF p. 130):** `AdditionalDocumentReference` entries with `DocumentTypeCode` `OnOffSale` and `schemeID`s `Ökc Seri No`, `Ökc Fiş Tarihi`, `Ökc Fiş No`, `Ökc ZNo`.

### 4.13 Objects defined but not referenced (PDF p. 25, 52–54)

`ReceiverCustomerInfo` (buyer name, address, `TaxOffice`, `InvoiceSendType`), `InvoiceTax` / `InvoiceTaxItem` (`TaxableAmount`, `TaxAmount`, `TaxCode`), `OnlineSaleInfo`, `ShippingInfo` and `PaymentRecorderInfo` (non-DTO twins of §4.4) and `ReplyInvoiceRawResultItem` are all defined, but no current field or operation references them. Most were added in v1.1.5 (PDF p. 6–7). The WSDL will show where, if anywhere, they attach.

### 4.14 Export, transport and scenario annexes (PDF p. 56–70, 106–115, 126–135)

Not needed for ikas domestic sales. Listed so the implementer knows they exist.

- **Delivery and transport objects** (`Delivery`, `Location`, `Despatch`, `DeliveryTerms`, `Shipment`, `TransportHandlingUnit`, `Package`, `ContainedPackage`, `GoodsItem`, `TransportEquipment`, `TransportMeans`, `Temperature`, `Dimension`, `Stowage`, `Air/Road/Rail/MaritimeTransport`, `HazardousGoodsTransist`, `ShipmentStage`, `Measure`) (PDF p. 56–70). Their required fields are required only for **export** invoices.
- **Yolcu Beraber (tax-free, `ProfileID` 4 / `YOLCUBERABERFATURA`)** (PDF p. 106–109): the buyer is the Customs and Trade Ministry, the tourist goes in `BuyerCustomerParty` (`PARTYTYPE` = `TAXFREE`, passport required), and the intermediary goes in `TaxRepresentativeParty` (`ARACIKURUMVKN`, `ARACIKURUMETIKET`).
- **İhracat (export, `ProfileID` 3 / `IHRACAT`)** (PDF p. 109–115): the buyer is the Customs and Trade Ministry, the foreign buyer goes in `BuyerCustomerParty` (`PARTYTYPE` = `EXPORT`), there is 0 VAT with exemption code 301, and each line needs delivery terms, GTİP, packaging and transport mode. The status flow resembles a commercial invoice (accepted or rejected by the ministry).
- **SGK** (`InvoiceType` 7) (PDF p. 126–134) and **Kamu** (public-sector buyers: `ReceiverAlias` containing `@muhasebat.gov.tr`, type Temel, and `OriginCountry`, `ItemClassificationCode`, `PayeeFinancialAccount` filled) (PDF p. 134–135).

---

## 5. Code Tables

(PDF p. 79, 100–104, 115–128)

### 5.1 `ResponseCode` (PDF p. 100)

| ResponseCode | Message | Status |
| --- | --- | --- |
| `0000` | İŞLEM BAŞARILI | 0 |
| `0001` | Sistem hatası oluştu. | −1 |
| `0002` | Zarf mükellef için tanımlanan formatta değil. | −1 |
| `0003` | Alıcı efatura üyesi değil. | −1 |
| `0004` | Kurumdan hata alındı.+[Kurum Hatası] | −1 |
| `0005` | Gelen postanızda fatura yok. | 0 |
| `0006` | Kullanıcı adı ve şifre yanlış. | −1 |
| `0007` | Dosya boyutu büyük. | −1 |
| `0008` | RefNumber tanımlı değil. | −1 |
| `0009` | Mutabakat bilgisi hazır değil. | −2 |
| `0010` | Ticari fatura değil. | −1 |
| `0011` | Eksik bilgi gönderdiniz. | −1 |
| `9999` | Bu zarf zaten sistemde var. | **0** |

### 5.2 `ResponseStatus` (PDF p. 102)

The values the `Status` field of a response can take.

| Code | Name | Açıklama |
| --- | --- | --- |
| −2 | Retry | İşlem tekrar denenmeli. |
| 0 | Success | İşlem başarılı. |
| −1 | Failure | İşlem başarısız. |

### 5.3 `InvoiceStatusType` (PDF p. 100)

| Status | Message | Açıklama |
| --- | --- | --- |
| 1 | Error | Hatalı |
| 2 | Processing | İşleniyor |
| 3 | Completed | Başarıyla Tamamlandı |
| 4 | PendingReply | Alıcıdan Yanıt Bekleniyor |
| 5 | Accepted | Kabul Edildi |
| 6 | Rejected | Reddedildi |

### 5.4 `EnvelopeStatus` (PDF p. 100–101)

| Code | Name | Açıklama |
| --- | --- | --- |
| 0 | Initial | İşleniyor |
| 1 | SchemaValidationError | Şema Hatası Oluştu |
| 2 | Signed | İmzalandı / Gönderilecek |
| 3 | SignError | İmza Başarısız |
| 4 | InvalidSignature | Geçersiz İmza |
| 5 | InvoiceAccepted | Fatura Kabul Edildi |
| 6 | InvoiceRejected | Fatura Reddedildi |
| 7 | Enqueued | Kuyruğa Eklendi |
| 8 | ProcessingInQueue | Kuyruk'da İşleniyor |
| 9 | InvalidZipFile | Zip Dosyası Değil |
| 10 | InvalidEnvelopeId | Zarf Id Geçersiz |
| 11 | ArchiveCopyError | Zarf Arşivden Kopyalanamadı |
| 12 | ZipDecompressError | Zip Dosyası Açılamadı |
| 13 | ZipNotContainsFile | Zip Bir Dosya İçermeli |
| 14 | ZipContentNotValidXml | Geçersiz Xml İçeriği |
| 15 | EnvelopeIdNotMatchWithXml | Zip İçeriği XML Olmalı |
| 16 | DocumentDecomposeError | Döküman Ayrıştırılamadı |
| 17 | EnvelopeIdNotFound | Zarf Id Bulunamadı |
| 18 | EnvelopeIdNotMatchWithFileName | Zarf Id ve Zip Dosya Adı Aynı Olmalı |
| 19 | InvalidVersion | Geçersiz Versiyon |
| 20 | SchematronValidationError | Schematron Kontrolü Sonucu Hatalı |
| 21 | XmlSchemaValidationError | Xml Şema Kontrolü Sonucu Hatalı |
| 22 | SignatureOwnerIdentifierNotFound | İmza Sahibi Alınamadı |
| 23 | SignatureNotSaved | İmza Kaydedilemedi |
| 24 | InvoiceAlreadyExists | Zarf Daha Önce Kullanılan Bir Fatura Barındırıyor |
| 25 | PermissionNotValidated | Yetki Kontrolü Yapılamadı |
| 26 | SenderPermissionNotExists | Gönderici Birim Yetkisi Yok |
| 27 | ReceiverPermissionNotExists | Posta Kutusu Yetkisi Yok |
| 28 | SignaturePermissionsNotValidated | İmza Yetkisi Kontrol Edilemedi |
| 29 | SignatureOwnerPermissionDenied | İmza Sahibi Yetkisiz |
| 30 | AddressNotValidated | Adres Kontrol Edilemedi |
| 31 | AddressNotFound | Adres Bulunamadı |
| 32 | SystemResponseNotPrepared | Sistem Yanıtı Hazırlanamadı |
| 33 | SystemError | Sistem Hatası |
| 34 | SuccessfullyProcessed | Başarıyla İşlendi |
| 35 | DocumentNotDelivered | Döküman Bulunan Adrese Gönderilemedi |
| 36 | DocumentDeliverFailure | Döküman Gönderimi Başarısız |
| 37 | PendingTargetSystemResponse | Hedeften Sistem Yanıtı Gelmedi |
| 38 | TargetSystemError | Hedef Sistemden Başarısız Yanıtı Alındı |
| 39 | SuccessfullyDelivered | Başarıyla Teslim Edildi |
| 40 | InvalidHashCode | Özet Değerler Eşit Değil |
| 41 | EnvelopeAlreadyExists | Zarf Daha Önce Kullanıldı |
| 42 | EnvelopeArchiveFailure | Zarf Arşive Eklenemedi |
| 43 | EnvelopeQueueFailure | Zarf Kuyruğa Eklenemedi |
| 44 | EnvelopeSystemError | Zarf Sistem Hatası |
| 45 | InvalidEnvelopeName | Geçersiz Zarf Adı |

The PDF does not mark which values are final.

### 5.5 `EmailStatusType` (PDF p. 103)

| Status | Message | Açıklama |
| --- | --- | --- |
| 0 | Pending | Gönderiliyor |
| 1 | Processing | Sorgulanıyor |
| 2 | Waiting | Gönderilmeyi Bekliyor |
| 3 | Error | Gönderilemedi |
| 4 | Completed | Gönderildi |
| 5 | SendedWaitingInquiry | Gönderildi - Sorgulanıyor |
| 6 | Readed | Gönderildi - Okundu |
| 7 | NotFound | Email Gönderim Bilgisi Bulunmamaktadır. |

### 5.6 `ReplyState` (PDF p. 101)

| Status | Message | Açıklama |
| --- | --- | --- |
| 1 | Accepted | Kabul |
| 2 | Rejected | Red |

### 5.7 `ScenarioType` (PDF p. 102)

The value of `InvoiceBody.ProfileID`.

| Code | Name | Açıklama |
| --- | --- | --- |
| 1 | Basic | Temel |
| 2 | Commercial | Ticari |
| 3 | Custom | İhracat |
| 4 | TaxFree | YolcuBeraber |

No e-Arşiv value exists ([§1](#how-the-kind-is-chosen)).

### 5.8 `InvoiceType` (PDF p. 102)

The value of `InvoiceTypeCode`, in both the header and the body.

| Code | Name | Açıklama |
| --- | --- | --- |
| 1 | Sale | Satış: Her türlü mal ve hizmet satışı ile ilgili düzenlenen faturalar için |
| 2 | Cancellation | İade: Bir malın iadesi amacıyla **alıcı tarafından** düzenlenen faturalar |
| 3 | Witholding | Witholding: Tevkifat içeren faturalar |
| 4 | Exceptional | İstisna: vergi istisnası içeren faturalar |
| 5 | ExportRegistered | İhraç Kayıtlı: ihraç kayıtlı faturalar |
| 6 | SpecialBase | Özel Matrah: özel matrah faturaları |
| 7 | SGK | SGK |

The history: v1.2.1 introduced 3–6 with 5 = VehicleRegistry; v1.2.4 removed *Araç tescil*; v1.2.5 added *5 – İhraç Kayıtlı* (PDF p. 9, 12).

### 5.9 `InvoiceSendType` (PDF p. 102)

| Code | Name | Açıklama |
| --- | --- | --- |
| 1 | SendViaEMail | Fatura E-Mail ile iletilsin |
| 2 | SendViaPost | Fatura Kağıt olarak iletilsin |

### 5.10 `InvoiceMembershipType` (PDF p. 102–103)

See [§1](#the-two-kinds--invoicemembershiptype-pdf-p-102103): 1 `EInvoiceType`, 2 `EArchiveType`.

### 5.11 `InvoiceSaleType` (PDF p. 103)

| Code | Name | Açıklama |
| --- | --- | --- |
| 1 | NormalOrder | Normal Satış |
| 2 | OnlineOrder | İnternet Satışı |

### 5.12 `ShippingAgentType` (PDF p. 103)

| Code | Name | Açıklama |
| --- | --- | --- |
| 1 | RealEntity | Gerçek |
| 2 | LegalEntity | Tüzel |

### 5.13 Online payment types (PDF p. 50, 53)

Free-text values listed for `OnlineSaleInfoDTO.PaymentType`: `KREDIKARTI/BANKAKARTI`, `EFT/HAVALE`, `KAPIDAODEME`, `ODEMEARACISI`, `DIGER`.

### 5.14 `ViewContentType`

See [§3](#viewcontenttype-pdf-p-79-81-89-90-91): 1 UBL, 2 EXCEL, 3 HTML, 4 PDF.

### 5.15 `InfoReceiptType` (PDF p. 103)

ÖKC receipt types.

| Code | Name | Açıklama |
| --- | --- | --- |
| 1 | AVANS | Avans |
| 2 | YEMEK_FIS | Yemek Fişi |
| 3 | EFATURA | E-Fatura |
| 4 | EFATURA_IRSALIYE | E-Fatura Irsaliye |
| 5 | EARSIV | E-Arşiv |
| 6 | EARSIV_IRSALIYE | E-Arşiv Irsaliye |
| 7 | FATURA | Fatura |
| 8 | OTOPARK | Otopark |
| 9 | FATURA_TAHSILAT | Fatura Tahsilat |
| 10 | FATURA_TAHSILAT_KOMISYONLU | Fatura Tahsilat Komisyonlu |

### 5.16 `TransportModeCode` (PDF p. 104)

0 Transport mode not specified · 1 Maritime transport · 2 Rail transport · 3 Road transport · 4 Air transport · 5 Mail · 6 Multimodal transport · 7 Fixed transport installations · 8 Inland water transport · 9 Transport mode not applicable.

### 5.17 `TaxScheme` (PDF p. 115–116)

The value of `TaxSubtotal.TaxCategorySchemeCode`.

| Vergi Kodu | Açıklama | Kısa Adı |
| --- | --- | --- |
| `0003` | GELİR VERGİSİ STOPAJI | STPJ |
| `0015` | GERÇEK USULDE KATMA DEĞER VERGİSİ | KDV GERCEK |
| `0061` | KAYNAK KULLANIMI DESTEKLEME FONU KESİNTİSİ | KKDF KESİNTİ |
| `0071` | PETROL VE DOĞALGAZ ÜRÜNLERİNE İLİŞKİN ÖZEL TÜKETİM VERGİSİ | ÖTV 1.LİSTE |
| `0073` | KOLALI GAZOZ, ALKOLLÜ İÇEÇEKLER VE TÜTÜN MAMÜLLERİNE İLİŞKİN ÖZEL TÜKETİM VERGİSİ | ÖTV 3.LİSTE |
| `0074` | DAYANIKLI TÜKETİM VE DİĞER MALLARA İLİŞKİN ÖZEL TÜKETİM VERGİSİ | ÖTV 4.LİSTE |
| `0075` | ALKOLLÜ İÇEÇEKLERE İLİŞKİN ÖZEL TÜKETİM VERGİSİ | ÖTV 3A LİSTE |
| `0076` | TÜTÜN MAMÜLLERİNE İLİŞKİN ÖZEL TÜKETİM VERGİSİ | ÖTV 3B LİSTE |
| `0077` | KOLALI GAZOZLARA İLİŞKİN ÖZEL TÜKETİM VERGİSİ | ÖTV 3C LİSTE |
| `1047` | DAMGA VERGİSİ | DAMGA V |
| `1048` | 5035 SAYILI KANUNA GÖRE DAMGA VERGİSİ | 5035SKDAMGAV |
| `4080` | ÖZEL İLETİŞİM VERGİSİ | Ö.İLETİŞİM V |
| `4081` | 5035 SAYILI KANUNA GÖRE ÖZEL İLETİŞİM VERGİSİ | 5035ÖZİLETV. |
| `9015` | KATMA DEĞER VERGİSİ TEVKİFATI | KDV TEVKİFAT |
| `9021` | 4961 BANKA SİGORTA MUAMELELERİ VERGİSİ | 4961BANKASMV |
| `9077` | MOTORLU TAŞIT ARAÇLARINA İLİŞKİN ÖZEL TÜKETİM VERGİSİ (TESCİLE TABİ OLANLAR) | ÖTV 2.LİSTE |
| `8001` | BORSA TESCİL ÜCRETİ | BORSA TES.ÜC. |
| `8002` | ENERJİ FONU | ENERJİ FONU |
| `8003` | BELEDİYE TÜKETİM VERGİSİ | BEL.TÜK. VER |
| `8004` | TRT PAYI | TRT PAYI |
| `8005` | ELEKTRİK TÜKETİM VERGİSİ | ELK.TÜK.VER. |
| `8006` | TELSİZ KULLANIM ÜCRETİ | TK KULLANIM |
| `8007` | TELSİZ RUHSAT ÜCRETİ | TK RUHSAT |
| `8008` | ÇEVRE TEMİZLİK VERGİSİ | ÇEV. TEM |

(`0061`: the PDF's text layer reads `AYNAK KULLANIMI …` with the leading `K` displaced to the end of the row. It is shown here as `KAYNAK`.)

### 5.18 `PartyIdentification` schemes (PDF p. 122–123)

| Kodu | Adı | Kodu | Adı |
| --- | --- | --- | --- |
| `VKN` | Vergi Kimlik Numarası | `TCKN` | TC Kimlik Numarası |
| `HIZMETNO` | Hizmet No | `MUSTERINO` | Müşteri No |
| `TESISATNO` | Tesisat No | `TELEFONNO` | Telefon No |
| `DISTRIBUTORNO` | Distribütör No | `TICARETSICILNO` | Ticaret Sicil No |
| `TAPDKNO` | TAPDK No | `BAYINO` | Bayi No |
| `ABONENO` | Abone No | `SAYACNO` | Sayaç No |
| `URETICINO` | Üretici No | `CIFTCINO` | Çiftçi No |
| `IMALATCINO` | İmalatçı No | `DOSYANO` | Dosya No |
| `HASTANO` | Hasta No | `EPDKNO` | *(no name given)* |
| `SUBENO` | *(no name given)* | `PASAPORTNO` | *(no name given)* |
| `ARACIKURUMETIKET` | *(no name given)* | `ARACIKURUMVKN` | *(no name given)* |
| `MERSISNO` | *(no name given)* | | |

The annexes also use `PARTYTYPE` (values `TAXFREE`, `EXPORT`), which is not in this list (PDF p. 107, 111).

### 5.19 Units — *Ölçü Birimleri* (PDF p. 124–126)

"The most frequently used units". GİB's full reference list is `CodeList_UnitCode_UNECE_7_04.xsd`, which is referenced but not embedded (PDF p. 126). The jewelry-relevant codes are in [§6.4](#64-units-and-currencies-for-jewelry-pdf-p-9-29-45-119-124126).

| Kod | Açıklama | Kod | Açıklama | Kod | Açıklama |
| --- | --- | --- | --- | --- | --- |
| AFF | AFİF birim fiyatı | AKQ | ATV birim fiyatı | AYR | ALTIN AYARI |
| B32 | KG-METRE KARE | BAS | BAS | C62 | ADET(UNIT) |
| CCT | TON BAŞINA TAŞIMA KAPASİTESİ | CPR | ADET-ÇİFT | D30 | BRÜT KALORİ DEĞERİ |
| D40 | BİN LİTRE | GFI | FISSILE İZOTOP GRAMI | GMS | GÜMÜŞ |
| GRM | GRAM | GT | GROSS TON | H62 | YÜZ ADET |
| K20 | KİLOGRAM POTASYUM OKSİT | K58 | KURUTULMUŞ NET AĞIRLIKLI KİLOGRAMI | K62 | KİLOGRAM-ADET |
| KFO | DİFOSFOR PENTAOKSİT KİLOGRAMI | KGM | KİLOGRAM | KH6 | KİLOGRAM-BAŞ |
| KHO | HİDROJEN PEROKSİT KİLOGRAMI | KMA | METİL AMİNLERİN KİLOGRAMI | KNI | AZOTUN KİLOGRAMI |
| KOH | KİLOGRAM POTASYUM HİDROKSİT | KPH | Kg POTASYUM OKSİD | KPR | KİLOGRAM-ÇİFT |
| KSD | %90 KURU ÜRÜN KİLOGRAMI | KSH | SODYUM HİDROKSİT KİLOGRAMI | KUR | URANYUM KİLOGRAMI |
| KWH | KİLOWATT SAAT | KWT | KİLOWATT | LPA | SAF ALKOL LİTRESİ |
| LTR | LİTRE | MTK | METRE KARE | MTQ | METRE KÜP |
| MTR | METRE | NCL | HÜCRE ADEDİ | NCR | KARAT |
| OMV | OTV Maktu Vergi | OTB | OTV birim fiyatı | PR | ÇİFT |
| R9 | BİN METRE KÜP | SET | SET | T3 | BİN ADET |
| DAY | GÜN | MON | AY | ANN | YIL |
| HUR | SAAT | D61 | DAKİKA | D62 | SANİYE |
| NIU | ADET | PA | PAKET | BX | KUTU |
| MGM | MİLİGRAM | 26 | TON | NT | NET TON |
| MMT | MİLİMETRE | CMT | SANTIMETRE | KTM | KILOMETRE |
| MLT | ML | MMQ | MM3 | CMK | CM2 |
| CMQ | CM3 | KJO | KJ | CLT | CL |
| APZ | TROY ONS | CEN | YÜZ ADET | KPO | KİLOGRAM POTASYUM OKSİT |
| MND | KURUTULMUŞ NET AĞIRLIKLI KG | 3I | KILOGRAM-ADET | KHY | HIDROJEN PEROKSIT KG |
| D32 | TERAWATT SAAT | GWH | GIGAWATT SAAT | MWH | MEGAWATT SAAT (1000 KW.H) |
| DMK | DESIMETRE KÜP | CTM | KARAT | SM3 | STANDART METREKÜP |
| TWH | BİN KİLOWATT SAAT | | | | |

### 5.20 Currencies — `CurrencyCode` (PDF p. 116–119)

An ISO-style list of about 170 codes. The ones that matter here: `TRY` Turkish Lira, `USD` US Dollar, `EUR` Euro, and the precious-metal codes `XAU` Gold, `XAG` Silver, `XPT` Platinum, `XPD` Palladium. Since UBL-TR 1.2, `TRY` replaces the old `TRL` for all operations (PDF p. 9).

### 5.21 Other code lists

- **Delivery terms — *Teslim Şartı Kodları*** (PDF p. 119–120): `CFR`, `CIF`, `CIP`, `CPT`, `DAF`, `DDP`, `DDU`, `DEQ`, `DES`, `EXW`, `FAS`, `FCA`, `FOB`. Export only.
- **Export-registered — *İhraç Kayıtlı Kodları*** (PDF p. 124): `701` İhraç Kayıtlı Faturalar · `702` DİİB ve Geçici Kabul Rejimi Kapsamındaki Satışlar · `703` 4760 s. ÖTV Kanununun 8/2 Md. Kapsamındaki İhraç Kayıtlı Satış.
- **SGK `AccountingCost`** (PDF p. 128): `SAGLIK_ECZ`, `SAGLIK_HAS`, `SAGLIK_OPT`, `SAGLIK_MED`, `ABONELIK`, `MAL_HIZMET`, `DIGER`. SGK only.
- **Special base, exemption and withholding codes:** see [§6](#6-tax-specifics-for-a-jeweler).

---

## 6. Tax Specifics for a Jeweler

(PDF p. 9, 12–13, 34, 44–48, 102, 112, 115, 119–126)

### 6.1 Special tax base — *özel matrah* (PDF p. 9, 102, 122)

- **Invoice type:** `InvoiceType` 6 `SpecialBase`, "Özel Matrah: özel matrah faturaları" (PDF p. 102). It goes into `InvoiceTypeCode` in both `OutgoingInvoiceHeader` and `InvoiceBody`.
- **Codes:** "If the invoice type is özel matrah, the following codes must be used" (PDF p. 122). **Gold is `805` and silver is `808`; both appear exactly as expected.**

| Kod | Açıklama |
| --- | --- |
| 801 | Milli piyango, spor-toto ve benzeri Devletçe organize edilen organizasyonlar |
| 802 | At yarışları ve diğer müşterek bahis ve talih oyunları |
| 803 | Profesyonel sanatçıların yer aldığı gösteriler ve konserler ile profesyonel sporcuların katıldığı sportif faaliyetler, maçlar ve yarışlar ve yarışmalar |
| 804 | Gümrük depolarında ve müzayede salonlarında yapılan satışlar |
| **805** | **Altından mamül veya altın ihtiva eden ziynet eşyaları ile sikke altınların teslim ve ithali** |
| 806 | Tütün mamülleri ve bazı alkollü içkiler |
| 807 | Gazete, dergi ve benzeri periyodik yayınlar |
| **808** | **Külçe gümüş ve gümüşten mamül eşya teslimleri** |
| 809 | Belediyeler tarafından yapılan şehiriçi yolcu taşımacılığında kullanılan biletlerin ve kartların bayiler tarafından satışı |
| 810 | Telefon kartı ve jeton satışları |
| 811 | Türkiye Şoförler ve Otomobilciler Federasyonu tarafından araç plakaları ile sürücü kurslarında kullanılan bir kısım evrakın basımı |

- **Which field carries the code: not stated.** The PDF has no özel matrah example and never names the element that holds 801–811. v1.2.1 says only that the new types (3 Withholding, 4 Exceptional, 6 SpecialBase) "must be used together with the related new fields", without naming them (PDF p. 9). The only coded tax-reason field in the object model is `TaxSubtotal.TaxCategoryExemptionReasonCode`, with free-text `TaxCategoryExemptionReason` (PDF p. 48). The export example uses that slot for exemption code 301 (PDF p. 112). **Putting 805 / 808 there is our inference, not the PDF's** — the test service accepts 805 there, on the workmanship line and on the invoice, on an e-Arşiv internet sale ([§9.0](#90-settled-by-the-test-service)).
- **The base amount:** `TaxSubtotal.TaxableAmount` is "the amount the tax is calculated on (matrah)" (PDF p. 47). **The PDF gives no rule for computing a special base and no example.**
- **Line or invoice level:** `TaxTotal` exists at invoice level (mandatory) and line level (optional) (PDF p. 47). The PDF does not say where the özel matrah code must sit, nor whether an invoice may mix özel matrah lines with normal-VAT lines (e.g. a gold ring and a leather strap).
- **e-Arşiv:** `InvoiceTypeCode` is marked `+` for e-Arşiv, so type 6 is not excluded on paper. Nothing more is said.

### 6.2 VAT exemption — *istisna* (PDF p. 12–13, 44, 102, 112, 120–122)

- **Invoice type:** `InvoiceType` 4 `Exceptional`, "İstisna: vergi istisnası içeren faturalar" (PDF p. 102).
- **How it is sent.** The only worked example is the export invoice (PDF p. 112). In UBL terms:
  - `TaxTotal/TaxAmount` = 0
  - `TaxSubtotal/TaxableAmount` = the base
  - `TaxSubtotal/TaxAmount` = 0
  - `TaxSubtotal/Percent` = 0
  - `TaxSubtotal/TaxCategory/TaxExemptionReasonCode` = `301`
  - `TaxSubtotal/TaxCategory/TaxExemptionReason` = "11/1-a Mal ihracatı"
  - `TaxScheme/Name` = `KDV`
  - `TaxScheme/TaxTypeCode` = `0015`

  In the object model these correspond by name to `TaxSubtotal.TaxCategoryExemptionReasonCode`, `TaxCategoryExemptionReason`, `TaxCategorySchemeName` and `TaxCategorySchemeCode` (PDF p. 48).
- **Per line:** `InvoiceLine.TaxTotal`: "where no tax amount can be entered, an exemption reason must be entered" (PDF p. 44).
- **`351` *İstisna olmayan diğer*:** added in v1.2.4 with the rule "**Satış ve İade'ler sadece bu kodu kullanabilir**", i.e. Sale (1) and Return (2) invoices may use only this code (PDF p. 12).
- **Jeweler-relevant code:** `230` *17/4-g Külçe Altın, Külçe Gümüş Ve Kiymetli Taşlarin Teslimi* (bullion gold and silver and precious stones).
- **History:** "partial exemption (*kısmi istisna*) codes were added" and "code 204 was removed" (24.12.2015, PDF p. 13). **Yet `204` is still in the list below, and the list does not mark which codes are partial.**

| Kod | Açıklama |
| --- | --- |
| 201 | 17/1 Kültür ve Eğitim Amacı Taşıyan İşlemler |
| 202 | 17/2-a Sağlık, Çevre Ve Sosyal Yardım Amaçlı İşlemler |
| 204 | 17/2-c Yabancı Diplomatik Organ Ve Hayır Kurumlarının Yapacakları Bağışlarla İlgili Mal Ve Hizmet Alışları |
| 205 | 17/2-d Taşınmaz Kültür Varlıklarına İlişkin Teslimler ve Mimarlık Hizmetleri |
| 206 | 17/2-e Mesleki Kuruluşların İşlemleri |
| 207 | 17/3 Askeri Fabrika, Tersane ve Atölyelerin İşlemleri |
| 208 | 17/4-c Birleşme, Devir, Dönüşüm ve Bölünme İşlemleri |
| 209 | 17/4-e Banka ve Sigorta Muameleleri Vergisi Kapsamına Giren İşlemler |
| 211 | 17/4-h Zirai Amaçlı Su Teslimleri İle Köy Tüzel Kişiliklerince Yapılan İçme Suyu teslimleri |
| 212 | 17/4-ı Serbest Bölgelerde Verilen Hizmetler |
| 213 | 17/4-j Boru Hattı İle Yapılan Petrol Ve Gaz Taşımacılığı |
| 214 | 17/4-k Organize Sanayi Bölgelerindeki Arsa ve İşyeri Teslimleri İle Konut Yapı Kooperatiflerinin Üyelerine Konut Teslimleri |
| 215 | 17/4-l Varlık Yönetim Şirketlerinin İşlemleri |
| 216 | 17/4-m Tasarruf Mevduatı Sigorta Fonunun İşlemleri |
| 217 | 17/4-n Basın-Yayın ve Enformasyon Genel Müdürlüğüne Verilen Haber Hizmetleri |
| 218 | 17/4-o Gümrük Antrepoları, Geçici Depolama Yerleri, Gümrüklü Sahalar ve Vergisiz Satış Yapılan Mağazalarla İlgili Hizmetler |
| 219 | 17/4-p Hazine ve Arsa Ofisi Genel Müdürlüğünün işlemleri |
| 220 | 17/4-r İki Tam Yıl Süreyle Sahip Olunan Taşınmaz ve İştirak Hisseleri Satışları |
| 221 | Geçici 15 Konut Yapı Kooperatifleri, Belediyeler ve Sosyal Güvenlik Kuruluşlarına Verilen İnşaat Taahhüt Hizmeti |
| 223 | Geçici 20/1 Teknoloji Geliştirme Bölgelerinde Yapılan İşlemler |
| 225 | Geçici 23 Milli Eğitim Bakanlığına Yapılan Bilgisayar Bağışları İle İlgili Teslimler |
| 226 | 17/2-b Özel Okulları, Üniversite ve Yüksekokullar Tarafından Verilen Bedelsiz Eğitim Ve Öğretim Hizmetleri |
| 227 | 17/2-b Kanunların Gösterdiği Gerek Üzerine Bedelsiz Olarak Yapılan Teslim ve Hizmetler |
| 228 | 17/2-b Kanunun (17/1) Maddesinde Sayılan Kurum ve Kuruluşlara Bedelsiz Olarak Yapılan Teslimler |
| 229 | 17/2-b Gıda Bankacılığı Faaliyetinde Bulunan Dernek ve Vakıflara Bağışlanan Gıda, Temizlik, Giyecek ve Yakacak Maddeleri |
| **230** | **17/4-g Külçe Altın, Külçe Gümüş Ve Kiymetli Taşlarin Teslimi** |
| 231 | 17/4-g Metal Plastik, Lastik, Kauçuk, Kağit, Cam Hurda Ve Atıkların Teslimi |
| 232 | 17/4-g Döviz, Para, Damga Pulu, Değerli Kağıtlar, Hisse Senedi ve Tahvil Teslimleri |
| 234 | 17/4-ş Konut Finansmanı Amacıyla Teminat Gösterilen ve İpotek Konulan Konutların Teslimi |
| 235 | 16/1-c Transit ve Gümrük Antrepo Rejimleri İle Geçici Depolama ve Serbest Bölge Hükümlerinin Uygulandığı Malların Teslimi |
| 236 | 19/2 Usulüne Göre Yürürlüğe Girmiş Uluslararası Anlaşmalar Kapsamındaki İstisnalar (İade Hakkı Tanınmayan) |
| 237 | 17/4-t 5300 Sayılı Kanuna Göre Düzenlenen Ürün Senetlerinin İhtisas/Ticaret Borsaları Aracılığıyla İlk Teslimlerinden Sonraki Teslim |
| 238 | 17/4-u Varlıkların Varlık Kiralama Şirketlerine Devri İle Bu Varlıkların Varlık Kiralama Şirketlerince Kiralanması ve Devralınan Kuruma Devri |
| 239 | 17/4-y Taşınmazların Finansal Kiralama Şirketlerine Devri, Finansal Kiralama Şirketi Tarafından Devredene Kiralanması ve Devri |
| 240 | 17/4-z Patentli Veya Faydalı Model Belgeli Buluşa İlişkin Gayri Maddi Hakların Kiralanması, Devri ve Satışı |
| 250 | Diğerleri |
| 301 | 11/1-a, Mal İhracatı |
| 302 | 11/1-a, Hizmet İhracatı |
| 303 | 11/1-a, Roaming Hizmetleri |
| 304 | 13/a, Deniz, hava ve demiryolu taşıma araçlarının teslimi ile inşa, tadil, bakım ve onarımları |
| 305 | 13/b, Deniz ve hava taşıma araçları için liman ve hava meydanlarında yapılan hizmetler |
| 306 | 13/c, Petrol aramaları ve petrol boru hatlarının inşa ve modernizasyonuna ilişkin yapılan teslim ve hizmetler |
| 307 | 13/c Maden Arama, Altın, Gümüş, ve Platin Madenleri İçin İşletme, Zenginleştirme Ve Rafinaj Faaliyetlerine İlişkin Teslim Ve Hizmetler [KDVGUT-(II/8-4)] |
| 308 | 13/d, Teşvikli yatırım mallarının teslimi |
| 309 | 13/e, Limanlara bağlantı sağlayan demiryolu hatları ile liman ve hava meydanlarının inşası, yenilenmesi ve genişletilmesi |
| 310 | 13/f, Ulusal güvenlik amaçlı teslim ve hizmetler |
| 311 | 14/1, Uluslararası taşımacılık |
| 312 | 15/a, Diplomatik organ ve misyonlara yapılan teslim ve hizmetler |
| 313 | 15/b, Uluslarası kuruluşlara yapılan teslim ve hizmetler |
| 314 | 19/2, Usulüne göre yürürlüğe girmiş uluslar arası anlaşmalar kapsamındaki istisnalar (İade hakkı tanınan) |
| 315 | 14/3, İhraç konusu eşyayı taşıyan kamyon, çekici ve yarı romorklara yapılan motorin teslimleri |
| 316 | 11/1-a, Serbest bölgelerdeki müşteriler için yapılan fason hizmetler |
| 317 | 17/4-s, Özürlülerin eğitimleri, meslekleri ve günlük yaşamlarına ilişkin araç-gereç ve bilgisayar programları |
| 318 | Geçici 29, 3996 sayılı Kanuna göre Yap-İşlet-Devret modeli çerçevesinde gerçekleştirilecek projeler, 3359 sayılı Kanuna göre kiralama karşılığı yaptırılan sağlık tesislerine ilişkin projeler ve 652 sayılı Kanun Hükmünde Kararnameye göre kiralama karşılığı yaptırılan eğitim öğretim tesislerine ilişkin projelere ilişkin teslim ve hizmetler |
| 319 | 13/g, Başbakanlık Merkez Teşkilatına yapılan araç teslimleri |
| 320 | Geçici 16 (6111 sayılı K.), İSMEP Kapsamında İstanbul İl Özel İdaresi'ne bağlı olarak faaliyet gösteren "İstanbul Proje Koordinasyon Birimi"ne yapılacak teslim ve hizmetler |
| 321 | Geçici 26, Birleşmiş Milletler (BM) ile Kuzey Atlantik Antlaşması Teşkilatı (NATO) temsilcilikleri ve bu teşkilatlara bağlı program, fon ve özel ihtisas kuruluşları ile İktisadi İşbirliği ve Kalkınma Teşkilatına (OECD) resmi kullanımları için yapılacak mal teslimi ve hizmet ifaları, bunların sosyal ve ekonomik yardım amacıyla bedelsiz olarak yapacakları mal teslimi ve hizmet ifaları ile ilgili bunlara yapılan mal teslimi ve hizmet ifaları |
| 322 | 11/1-a Türkiye'de İkamet Etmeyenlere Özel Fatura ile Yapılan Teslimler (Bavul Ticareti) |
| 323 | 13/ğ 5300 Sayılı Kanuna Göre Düzenlenen Ürün Senetlerinin İhtisas/Ticaret Borsaları Aracılığıyla İlk Teslimi |
| 350 | Diğerleri |
| 351 | İstisna olmayan diğer |

### 6.3 Withholding — *tevkifat* (PDF p. 9, 34, 45, 102, 115, 123–124)

- **Invoice type:** `InvoiceType` 3 `Witholding` (spelling as printed) (PDF p. 102).
- **Fields:** `InvoiceBody.WithholdingTaxTotals` : TaxTotal[] ("withholding details of withholding invoices", PDF p. 34) and `InvoiceLine.WithholdingTaxTotals` : TaxTotal[] (PDF p. 45). The tax-scheme code for VAT withholding is `9015` *KATMA DEĞER VERGİSİ TEVKİFATI* (PDF p. 115). **Which field carries the 6xx code is not stated.**
- No code names jewelry. `617` covers ingots obtained from scrap metal.

| Kod | Açıklama | Oran |
| --- | --- | --- |
| 601 | YAPIM İŞLERİ İLE BU İŞLERLE BİRLİKTE İFA EDİLEN MÜHENDİSLİK-MİMARLIK VE ETÜT-PROJE HİZMETLERİ [GT 117-Bölüm (3.2.1)] | 2/10 |
| 602 | ETÜT, PLAN-PROJE, DANIŞMANLIK, DENETİM VE BENZERİ HİZMETLER [GT 117-Bölüm (3.2.2)] | 9/10 |
| 603 | MAKİNE, TEÇHİZAT, DEMİRBAŞ VE TAŞITLARA AİT TADİL, BAKIM VE ONARIM HİZMETLERİ [GT 117-Bölüm (3.2.3)] | 5/10 |
| 604 | YEMEK SERVİS HİZMETİ [GT 117-Bölüm (3.2.4)] | 5/10 |
| 605 | ORGANİZASYON HİZMETİ [GT 117-Bölüm (3.2.4)] | 5/10 |
| 606 | İŞGÜCÜ TEMİN HİZMETLERİ [GT 117-Bölüm (3.2.5)] | 9/10 |
| 607 | ÖZEL GÜVENLİK HİZMETİ [GT 117-Bölüm (3.2.5)] | 9/10 |
| 608 | YAPI DENETİM HİZMETLERİ [GT 117-Bölüm (3.2.6)] | 9/10 |
| 609 | FASON OLARAK YAPTIRILAN TEKSTİL VE KONFEKSİYON İŞLERİ, ÇANTA VE AYAKKABI DİKİM İŞLERİ VE BU İŞLERE ARACILIK HİZMETLERİ [GT 117-Bölüm (3.2.7)] | 5/10 |
| 610 | TURİSTİK MAĞAZALARA VERİLEN MÜŞTERİ BULMA / GÖTÜRME HİZMETLERİ [GT 117-Bölüm (3.2.8)] | 9/10 |
| 611 | SPOR KULÜPLERİNİN YAYIN, REKLÂM VE İSİM HAKKI GELİRLERİNE KONU İŞLEMLERİ [GT 117-Bölüm (3.2.9)] | 9/10 |
| 612 | TEMİZLİK HİZMETİ [GT 117-Bölüm (3.2.10)] | 7/10 |
| 613 | ÇEVRE VE BAHÇE BAKIM HİZMETLERİ [GT 117-Bölüm (3.2.10)] | 7/10 |
| 614 | SERVİS TAŞIMACILIĞI HİZMETİ [GT 117-Bölüm (3.2.11)] | 5/10 |
| 615 | HER TÜRLÜ BASKI VE BASIM HİZMETLERİ [GT 117-Bölüm (3.2.12)] | 5/10 |
| 616 | 5018 SAYILI KANUNA EKLİ CETVELLERDEKİ İDARE, KURUM VE KURUŞLARA YAPILAN DİĞER HİZMETLER [GT 117-Bölüm (3.2.13)] | 5/10 |
| 617 | HURDA METALDEN ELDE EDİLEN KÜLÇE TESLİMLERİ [GT 117-Bölüm (3.3.1)] | 7/10 |
| 618 | HURDA METALDEN ELDE EDİLENLER DIŞINDAKİ BAKIR, ÇİNKO VE ALÜMİNYUM KÜLÇE TESLİMLERİ | 7/10 |
| 619 | BAKIR, ÇİNKO VE ALÜMİNYUM ÜRÜNLERİNİN TESLİMİ [GT 117-Bölüm (3.3.2)] | 7/10 |
| 620 | İSTİSNADAN VAZGEÇENLERİN HURDA VE ATIK TESLİMİ [GT 117-Bölüm (3.3.3)] | 9/10 |
| 621 | METAL, PLASTİK, LASTİK, KAUÇUK, KÂĞIT VE CAM HURDA VE ATIKLARDAN ELDE EDİLEN HAMMADDE TESLİMİ [GT 117-Bölüm (3.3.4)] | 9/10 |
| 622 | PAMUK, TİFTİK, YÜN VE YAPAĞI İLE HAM POST VE DERİ TESLİMLERİ [GT 117-Bölüm (3.3.5)] | 9/10 |
| 623 | AĞAÇ VE ORMAN ÜRÜNLERİ TESLİMİ [GT 117-Bölüm (3.3.6)] | 9/10 |
| 650 | DİĞERLERİ | 2/10, 5/10, 7/10, 9/10 |

(The PDF prints the section references with garbled brackets, such as `*GT 117-Bölüm (3.2.1)+`; they are normalised to `[…]` above.)

### 6.4 Units and currencies for jewelry (PDF p. 9, 29, 45, 119, 124–126)

`InvoicedQuantityUnitCode` is required on every line (PDF p. 44).

| Kod | Açıklama | Note |
| --- | --- | --- |
| `GRM` | GRAM | Weight |
| `MGM` | MİLİGRAM | Weight |
| `AYR` | ALTIN AYARI | Gold fineness (*ayar*) |
| `GMS` | GÜMÜŞ | Silver |
| `NCR` | KARAT | Karat. One of two karat codes |
| `CTM` | KARAT | Karat. One of two karat codes |
| `APZ` | TROY ONS | Troy ounce |
| `C62` | ADET(UNIT) | Piece. One of two piece codes |
| `NIU` | ADET | Piece. One of two piece codes |
| `PR` | ÇİFT | Pair (earrings) |
| `SET` | SET | Set |

- The PDF gives no guidance on choosing between `NCR` and `CTM`, or between `C62` and `NIU`.
- **A piece plus its weight:** a line can carry a second unit through `SubInvoiceLine`. Use only its `InvoicedQuantity` and leave its other optional elements empty (PDF p. 45).
- **Currency:** `DocumentCurrencyCode` is required, e.g. `TRY` (PDF p. 29). `XAU` (Gold) and `XAG` (Silver) exist in the currency list (PDF p. 119); the PDF says nothing about using them.

### 6.5 What the PDF does not tell a jeweler

- Which field carries özel matrah codes 805 / 808, and how the special base (`TaxableAmount`) is computed ([§6.1](#61-special-tax-base--özel-matrah-pdf-p-9-102-122)) — the field is settled for 805 and 808 ([§9.0](#90-settled-by-the-test-service)); the base is ours, in `Domain/Invoicing/SpecialBasePlan.cs`.
- Whether a single invoice may mix özel matrah, exempt and normal-VAT lines.
- Any VAT rate. The PDF lists no KDV percentages.

---

## 7. Idempotency, Duplicates and Inquiry

(PDF p. 4, 25, 27, 29, 79, 82–84, 88, 100–101)

### 7.1 The identifiers

| Identifier | Who assigns it | Where it lives | What the PDF says | Source |
| --- | --- | --- | --- | --- |
| `TrackNumber` | **We do** (the ERP) | `OutgoingInvoiceHeader`, echoed in `InvoiceResultItem` | "The ERP's unique number for the invoice", so ERPs can use their own unique numbers. Accepted as the key by `InvoiceInquiry`, `DownloadInvoice`, `CancelInvoice`, `ApproveDraftInvoice` and `RepeatEArchiveSms` | PDF p. 25, 27 |
| `ReferenceNumber` | PayFlex | `InvoiceResultItem` | PayFlex's unique number for the invoice | PDF p. 25 |
| `InvoiceNumber` / `InvoiceBody.ID` | Us or PayFlex, per configuration | Body; `InvoiceResultItem` | The value GİB accepts as the invoice number; its first three characters are the `InvoiceNumberPrefix` | PDF p. 25, 27–28 |
| `UUID` (ETTN) | **Us, optionally**; PayFlex generates it if we don't | `InvoiceBody` | The invoice's universal unique number | PDF p. 29 |
| `HashValue` | PayFlex | `InvoiceInquiry` response | The invoice's unique hash value | PDF p. 83 |
| `RequestNumber` | Us | `GetInvoices` / `GetInvoicesRaw` | New per request; **reuse it when repeating a failed request** (incoming only) | PDF p. 79 |

### 7.2 What the PDF says about duplicates

- **`IsOverrideWithRetry = true`** lets an already-sent invoice be sent again with the same `TrackNumber` and `InvoiceNumber` but **new invoice details** (added 07.02.2014, PDF p. 4; field on p. 27). This is an explicit override, not a safe resend.
- **`9999` *Bu zarf zaten sistemde var.*** ("this envelope is already in the system") has **`Status 0` (success)** (PDF p. 100).
- **`EnvelopeStatus` 24** *InvoiceAlreadyExists* ("the envelope contains an invoice used before") and **41** *EnvelopeAlreadyExists* (PDF p. 101).

### 7.3 What the PDF does not say

- What happens when the same `TrackNumber` is sent again **without** `IsOverrideWithRetry`: rejected, silently accepted, returned as `9999`, or issued twice.
- Whether `TrackNumber` must be unique per `InstitutionId`, per user, or globally, and its maximum length and allowed characters.
- In which states `IsOverrideWithRetry` is allowed (e.g. only after an error, never after GİB accepted the invoice).
- Whether a resend with the same `UUID` is detected as a duplicate.
- A way to look up an invoice by anything other than `ReferenceNumber` or `TrackNumber` (for example by our order number).

### 7.4 Polling status

- Right after `SendInvoices`, the invoice has only been **accepted for processing**. PayFlex reports it as *ALINDI* and delivers it asynchronously (PDF p. 82).
- Poll `InvoiceInquiry` with `ReferenceNumber` (from `InvoiceResultItem`) or `TrackNumber` (PDF p. 83). **The live service finds neither that way** — it takes the `UUID` or invoice number, [§9.0](#90-settled-by-the-test-service).
- **`IsCompleted`** says whether the sender – GİB – receiver flow has finished. **`InvoiceStatus`** ([§5.3](#53-invoicestatustype-pdf-p-100)) and **`EnvelopeStatus`** ([§5.4](#54-envelopestatus-pdf-p-100101)) give the detail. For a commercial e-Fatura, `4 PendingReply` precedes `5 Accepted` / `6 Rejected`. For e-Arşiv, also read `EmailStatus` ([§5.5](#55-emailstatustype-pdf-p-103)) and `IsCancelled`.
- **Not specified:** a polling interval, how long an invoice can stay in progress, which `EnvelopeStatus` values are final, and whether `IsCompleted = true` also covers failures.

**Our note:**

1. Persist the invoice attempt before calling PayFlex: tenant, ikas order, `TrackNumber`, and the `UUID` (ETTN) generated once. Afterwards record the `ReferenceNumber` and `InvoiceNumber` returned. Polling, cancel and download all need this row. It is a deliberate exception to Phase 1's "nothing about an order is stored" rule ([IKAS-INTEGRATION.md](IKAS-INTEGRATION.md)).
2. Treat a timeout or an unknown outcome as "maybe sent". Run `InvoiceInquiry` by the `UUID` before any resend.
3. Never set `IsOverrideWithRetry` automatically. It changes the content of a legal document.
4. Check every `InvoiceResultItem`, not only the call's `ResponseCode`. A batch answers `0000` even when some invoices failed (PDF p. 75).

---

## 8. Errors and Retries

(PDF p. 23–25, 74–100, 102)

### 8.1 Where failures show up

| Layer | Carrier | When | Source |
| --- | --- | --- | --- |
| Call | `ResponseHeader`: `ResponseCode`, `Message`, `Status` | Every response. **`Status` decides; code and message explain** | PDF p. 23–24, 100 |
| Invoice, synchronous | `InvoiceResultItem`: `ResponseStatus`, `ResponseCode`, `ResponseDescription` | Per invoice in `SendInvoices` / `Raw`. The call can be `0000` while an item failed | PDF p. 25, 75 |
| Invoice, asynchronous | `InvoiceInquiry`: `InvoiceStatus`, `EnvelopeStatus`, `EmailStatus` + descriptions | After acceptance; GİB-side failures such as schema, schematron, signature or mailbox permission | PDF p. 83, 100–101 |
| Transport | SOAP fault, HTTP status | **Not mentioned anywhere in the PDF** | — |

### 8.2 Retryability

The PDF's only retry signal is **`Status −2` "Retry — İşlem tekrar denenmeli"** (PDF p. 102), and the only code mapped to it is **`0009`** (reconciliation not ready). Every other failure code is `−1` Failure. The PDF does not say whether `−1` codes may be retried.

| Code | Status | PDF meaning | Our reading |
| --- | --- | --- | --- |
| `0000` | 0 | Success | Done; still check each item |
| `0001` | −1 | System error | Transient on its face, but not marked retryable. Inquire before resending |
| `0002` | −1 | Wrong envelope format for the taxpayer. In the flows: *FATURA BİLGİSİ EKSİK* (`SendInvoices`) or *format not defined for the taxpayer* (`SendInvoicesRaw`) | Fix the data; do not retry as-is |
| `0003` | −1 | Receiver is not an e-Fatura member | Re-decide the kind (e-Arşiv?); do not retry as-is |
| `0004` | −1 | Error from the institution + [institution error] | Read the appended text |
| `0005` | 0 | No incoming invoices | Success, nothing to fetch |
| `0006` | −1 | Wrong username or password | Credentials; do not retry |
| `0007` | −1 | File too large | Split the batch; the limit is unknown |
| `0008` | −1 | RefNumber not defined | Unknown reference; the invoice may not exist |
| `0009` | **−2** | Reconciliation info not ready | **Retry later** |
| `0010` | −1 | Not a commercial invoice | Reply sent to a non-commercial invoice |
| `0011` | −1 | Missing information | Fix the data |
| `9999` | 0 | Envelope already in the system | Treat as already sent; confirm with `InvoiceInquiry` |

### 8.3 Operation messages without codes

The PDF gives these outcomes without a response code:

- `CustomerInquiry`: invalid tax ID, or no mailbox (PDF p. 74).
- `CancelInvoice`: already cancelled, "warning message" (PDF p. 93).
- `ApproveDraftInvoice`: draft not found (PDF p. 94).
- `RepeatEArchiveSms`: *"Girdiğiniz bilgiler hatalıdır"*, *"Sms içeriği 160 karakter ile sınırlıdır!"*, *"Cep Telefonu formatı (+90)5_________ şeklinde olmalıdır."* (PDF p. 95–96).

**Our note:** because the PDF is silent on SOAP faults and timeouts, treat any transport failure during `SendInvoices` as "outcome unknown" and settle it with `InvoiceInquiry` by the `UUID` ([§7.4](#74-polling-status)). Retry freely only for read-only calls (`CustomerInquiry`, `GetCustomers`, `InvoiceInquiry`, `DownloadInvoice`, `PreviewInvoice`) and for `Status −2`.

---

## 9. Open Questions for Phase 2

(Derived from the gaps noted above; page references point to the relevant PDF passage.)

### 9.0 Settled by the test service

Asked of `efaturatest.innova.com.tr` with the test institution Innova handed over (October 2026). Where these contradict the PDF, these win. **Only e-Arşiv invoices have been sent** — internet sales and counter sales (a fiş). Never tried: an e-Fatura. The probes are `PayFlexTestEnvironmentTests`, opt-in on the `PAYFLEX_TEST_*` environment variables.

- **SOAP 1.1 only** — the test host answers nothing but the WSDL; there is no REST. The header field is `Username`.
- **Codes the PDF does not list:** wrong institution, user or password is `1375` *Girdiğiniz bilgiler hatalıdır.* (not `0006`); a prefix the institution lacks is `1388`; an invoice `InvoiceInquiry` cannot find is `1008` (not `0008`).
- **`1050` *Kontrol başarısız.* is one code for many faults** — a wrong sender unit (*Gönderici Etiketi hatalı girilmiştir*, the account's fault) and a missing 805 reason (*vergi muafiyeti girilmelidir*, the invoice's). Only the words tell them apart, so a 1050 whose words name the *Gönderici Etiketi* is kept under our own code `1050-SenderUnit` (`PayFlexCodes.OfRefusal`); every other refusal keeps PayFlex's code as it came, and one with no code is kept with none. That code and envelope status `26` (`E26`, *Gönderici Birim Yetkisi Yok*) are account faults (`PayFlexCodes.AccountFault`): the issue answers `Invoicing.PayFlex.SenderUnitRejected`, and the automatic run halts the tenant instead of telling the owner the order was refused — at the send for the 1050, and when a later question finds the envelope at 26. The screens show PayFlex's code as PayFlex gave it (`InvoiceStateDto.PayFlexCode`: `1050`, envelope status `26`), never our filing code.
- **An e-Arşiv prefix is either for normal (counter) sales or for internet sales** (`GetPrefix`: `PrefixType`, `SubPrefixType`), and an ikas order needs an internet-sale one — a normal-sale prefix is refused at send with `1388`; a fiş is numbered from the normal-sale one. The test institution has `ARI` (e-Arşiv, internet), `KGA` (e-Arşiv, normal) and `KGF` (e-Fatura). Saving an account checks the kind of each prefix.
- **PayFlex numbers the invoice** from the prefix when `InvoiceBody.ID` is empty, and prints our `UUID` as the ETTN.
- **e-Arşiv header:** `InvoiceMembershipType` 2, `ReceiverAlias` empty, `ProfileID` 1 — PayFlex prints the scenario as `EARSIVFATURA` itself; 5 is refused. The `SenderAlias` is the account's e-Arşiv sender unit (*gönderici birim*) — the test institution's is `earchive`.
- **The sender unit is checked, and each kind has its own** (live, draft sends, 2026-10-16): an e-Arşiv invoice under `earchive`, under the e-Fatura unit `urn:mail:defaultgb@…` or under `urn:mail:earchivegb@example-corp-long.com` is refused with 1050 *Gönderici Etiketi hatalı girilmiştir*; an empty one was accepted — and so was **`urn:mail:earchivegb@example-corp`**, the e-Arşiv unit as the institution's portal names it. An e-Fatura draft was accepted under both `urn:mail:defaultgb@example-corp` and the long `urn:mail:defaultgb@example-corp-long.com`. The PDF only says the field is required for both kinds (p. 27). So the account keeps one unit per kind, both required (`PayFlexAccount.EInvoiceSenderAlias`, `EArchiveSenderAlias`). A draft that is accepted takes an invoice number: `SUO2026000000001`/`…02` (deleted) and `SUO2026000000003`, `SUF2026000000001`/`…02` (kept on the owner's word) went that way.
- **An internet sale needs `OnlineSaleInfo.ShippingInfo`** — the carrier's title and tax number — or it is refused. `OnlineSaleInfo` alone is enough: PayFlex writes the OnlineSale references and "Bu satış internet üzerinden yapılmıştır" itself. `KREDIKARTI/BANKAKARTI` is accepted.
- **Özel matrah 805 is accepted with a 0% gold line and a 20% workmanship line** (`InvoiceTypeCode` 6): the workmanship line's `TaxSubtotal` has `TaxableAmount` = its amount, `Percent` 20 and `TaxCategoryExemptionReasonCode` 805 with its reason text; the gold line's has `Percent` 0 and no code. The invoice's `TaxTotal` has one subtotal per line, **both** coded 805 with the reason — a 0% subtotal without it is refused (`1050` *vergi muafiyeti girilmelidir*). `TaxExclusiveAmount` = total − VAT. PayFlex prints the 805 reason once for every **line** that carries the code, which is why the gold line carries none. A normal sale (type 1) with a 351 gold line is accepted too — not used.
- **An exemption invoice (`InvoiceTypeCode` 4, `ISTISNA`) is accepted with the same two lines** (2026-10-06): the 0% gold line's `TaxSubtotal` carries `TaxCategoryExemptionReasonCode` 230 ("17/4-g Külçe Altın, Külçe Gümüş Ve Kiymetli Taşlarin Teslimi"), the 20% workmanship line's none, and the invoice's `TaxTotal` codes only its 0% subtotal. PayFlex prints "Fatura Tipi: ISTISNA" and "Vergi İstisna Muafiyet Sebebi: 230-17/4-g …" — as the tenant's accountant's own invoice does.
- **A counter sale's e-Arşiv is accepted from the normal-sale prefix** with `InvoiceSaleType` 1, no `OnlineSaleInfo` and no `OrderReference`.
- **A standard invoice (`InvoiceTypeCode` 1) is accepted with a line per item**, each one unit at its net price, and one invoice-level `TaxSubtotal` per rate — not one per line. PayFlex prints the type as `SATIS`.
- **Silver's special base, code 808, is accepted** in the place 805 goes; **a special base is accepted at 1% and at 10%** as at 20%.
- **PayFlex's test template prints an invoice's notes on one line**, with nothing between them ("Fiş No: 2026-00002Ürünler: …") — its rendering, not our payload: they are sent as separate notes.
- **`CustomerInquiry` takes a TCKN as it takes a VKN** (2026-10-16): the test registry (20,000 customers, about 6,000 of them under a TCKN) answers a registered TCKN with `IsExists` true and its mailbox, and an unregistered TCKN, GİB's unidentified `11111111111` and an unregistered VKN alike with code `0000` and `IsExists` false — never an error. The live service answers the same (2026-10-16), malformed numbers included, so only a `0000` answers the question. A person is asked about under their TCKN at a live issue, and a registered one is billed an e-Fatura; a buyer with no number is not asked, and in the test environment nobody a TCKN names is (a stand-in goes instead).
- **The seller's tax number printed is the institution's**, whatever the payload carries.
- **`InvoiceInquiry` needs `OperationDirectionType` 2** (outgoing, a field the PDF does not list) and the `UUID` or the invoice number — not the `TrackNumber`, and no `ReferenceNumber`. An e-Arşiv invoice reads `InvoiceStatus` 3, `IsCompleted` true, `EnvelopeStatus` −1 within minutes of being sent.
- **`DownloadInvoice`** by `TrackNumber` with `ViewContentType` 4 returns an e-Arşiv invoice's PDF.
- **`PreviewInvoice` takes no number** (2026-10-20): the `OutgoingInvoice` a send would carry (header + body), with `ViewContentType` 4 or 3, comes back `0000` as a PDF or HTML with "Fatura No:" empty and a red "SURETİR" watermark. The `ARI` prefix's `GetPrefix.Counter` stood at 843 before and after three previews, and the next real send took `ARI2026000000844` — no number skipped. A draft send (`IsDraft`), by contrast, does take a number (above).
- **Throughput, one institution:** a send takes ~0.5 s; one `SendInvoices` call took 50 invoices without complaint but at the same ~0.4 s each, and eight sends at once finished in the time of ~eight in a row — sends for one institution (one prefix's numbering) look serialised, so neither batching nor parallel calls speed up a single tenant. Inquiries scale (16 at once, no refusal). No throttling was hit; whether other institutions' sends wait on each other, and the real limits, are Innova's to answer (§9.1).

### 9.1 Ask PayFlex / Innova

1. **Credentials per environment:** `InstitutionId`, `UserName`, `Password` and `OriginatorUserId` for test and production. Is `InstitutionId` per taxpayer, so that each jeweler tenant has its own and credentials are stored per tenant, or can KuyumSmart act as one integrator for many tenants? (PDF p. 22–23)
2. **Current spec and WSDL:** is v1.2.25 (last revised 27.06.2019) still current? We need the production WSDL URL, `ÖrnekKod.txt` and the SGK sample files, which are referenced but not embedded, and confirmation that the 2019 code lists (istisna, tevkifat, units) match what the service validates today. (PDF p. 15, 22, 128, 134)
3. **Mixed invoices:** whether özel matrah and normal-VAT lines may share one invoice (808 taking 805's shape is settled — §9.0). (PDF p. 9, 47–48, 102, 122)
4. **e-Fatura sends:** whether an e-Fatura accepts the same special-base shape — never tried as a send (its sender unit and mailbox are settled: [§9.0](#90-settled-by-the-test-service)). (PDF p. 27–28)
5. **Duplicate behaviour:** what happens when a `TrackNumber` or `UUID` is resent without `IsOverrideWithRetry`? What is `TrackNumber`'s uniqueness scope? When is `IsOverrideWithRetry` allowed? Does `9999` apply to invoices or only to envelopes? (PDF p. 4, 27, 100)
6. **Inquiry:** which statuses are final for an e-Fatura, what polling interval is acceptable, and are there rate limits? (PDF p. 83)
7. **Limits:** maximum invoices per `SendInvoices` call, maximum payload size (`0007`), timeouts, and throttling. (PDF p. 75, 100)
8. **SOAP faults:** does the service ever return SOAP faults or non-200 HTTP statuses, and for what?
9. **`CustomerInquiry`:** (a TCKN is accepted — [§9.0](#90-settled-by-the-test-service)) what does a mixed request return (some registered, some not; error or `IsExists = false`)? Is there a maximum list size? Is caching `GetCustomers` recommended? (PDF p. 73–74, 87)
10. **`CancelInvoice`:** is there a time window, may `CancellationTime` be backdated, and is the buyer notified? How is an issued **e-Fatura** reversed, given the API has no cancel for it? (PDF p. 92–93)
11. **SMS:** where does the SmartMessage (ODC) `JobId` come from, and is the `(+90)` in the GSM format literal? (PDF p. 70–71, 95)
12. **Unexplained fields:** `OperationSourceCode`, `ExternalDepartmentId`, `InvoiceLabels`, `OriginatorUserId` and `InstitutionSourceCode`: what are they for, and should a multi-store tenant set them? (PDF p. 23, 27–28, 79)
13. **Reconciliation:** are `DoReconciliation`, `GetReconciliationDetail` and `GetReconciliationInquiry` expected of an integrator? What values does `ReconciliationStatus` take? (PDF p. 96–99)
14. **İstisna list:** is `204` valid or removed? Which codes are partial exemptions? Does the "Sale and Return may use only `351`" rule still hold? (PDF p. 12–13, 120–122)

### 9.2 Ask the tenant (and its accountant)

Orders invoiced elsewhere are decided — see [IKAS-INTEGRATION.md § Phase 2](IKAS-INTEGRATION.md#phase-2--payflex-e-invoicing).

1. **e-Fatura vs e-Arşiv rule:** confirm with the accountant when a buyer with a VKN must get an e-Fatura, and what to do when an ikas order carries no TCKN or VKN. The PDF requires `ReceiverIdentityNumber` and at least one `PartyIdentification`, and gives no fallback value. (PDF p. 27, 38, 50)
2. **e-Arşiv delivery:** e-mail (`InvoiceSendType` 1) or paper (2), and whether to add SMS (needs a SmartMessage `JobId` and an `SmsBody` template). (PDF p. 28, 70–71, 102)
3. **Draft or direct:** issue directly, or send `IsDraft = true` and approve in PayFlex (`ApproveDraftInvoice`)? (PDF p. 27, 93)
4. **`IsWayBill`:** should internet-sale invoices be marked *irsaliye yerine geçer*? The field is required. (PDF p. 28)
5. **Tax treatment per product:** which lines are özel matrah 805 (gold jewelry, coins), 808 (silver), exempt 230 (bullion, precious stones), or normal VAT. Which unit codes to use (`GRM`, `C62` / `NIU`, `AYR`), and whether weight goes on a `SubInvoiceLine`. (PDF p. 45, 120–126)
6. **Returns and refunds:** the PDF defines `InvoiceType` 2 (*İade*) as issued **by the buyer**. For a returned ikas order, is the answer `CancelInvoice` (e-Arşiv only), a buyer-issued return invoice, or something else? (PDF p. 92, 102)
7. **Timing:** how soon after the ikas order or shipment the invoice must be issued, and which date goes in `IssueDateTime`. (PDF p. 29, 50–51)

### 9.3 Contradictions in the PDF to settle against the live WSDL

Those the test service settled (`Username`, the inquiry keys, e-Arşiv's `ReceiverAlias`, the payment-type spelling, PDF output) are in [§9.0](#90-settled-by-the-test-service).

| # | Contradiction | Source |
| --- | --- | --- |
| 1 | `SendInvoicesResponse` "has no field besides ResponseHeader", yet lists `Items` (also `SendInvoicesRawResponse`) | PDF p. 74–75, 77 |
| 2 | `DownloadInvoice` marks both keys `Evet`; the prose says "at least one" | PDF p. 88–89 |
| 3 | `InvoiceNumberPrefix` is required; history says an empty value falls back to the first prefix | PDF p. 4, 27 |
| 4 | `InvoiceBody` lists both `AllowanceCharges` and `AllowanceCharge`; `InvoiceLine` lists both `Notes` and `Note` (renamed in v1.2.3) | PDF p. 12, 31, 34, 44 |
| 5 | `DocumentReference.IssueDate` is required; the OnlineSale examples send it nil | PDF p. 35, 128 |
| 6 | ÖKC data: `OKCBF` / `BillingReference` (p. 105) vs `OnOffSale` entries (p. 130); receipt-type spellings `E-FATURA` vs `EFATURA` | PDF p. 103, 105, 130 |
| 7 | `204` is "removed" yet still listed | PDF p. 13, 120 |
| 8 | Reconciliation headers: none (`DoReconciliation`), `ResponseHeader` on a request (`GetReconciliationDetail`), `RequestHeader` on a response (`GetReconciliationInquiry`); three count fields untyped | PDF p. 96–98 |
| 9 | Operation names: `DonwloadInvoice`, `ReconciliationInquiry` vs heading `GetReconciliationInquiry`, `PreviewInvoice Raw` | PDF p. 88, 91, 98 |
| 10 | `InvoiceFormatType` and `InvoiceMetaData` are in the history but in no current table | PDF p. 6–7 |
| 11 | The e-Arşiv failure flow repeats the e-Fatura text "receiver is not an e-Fatura receiver" | PDF p. 76, 78 |
| 12 | The `InvoiceInquiry` flow speaks of `RefProvision` / batch status; the response is single-invoice | PDF p. 2, 83–84 |
| 13 | `0002` has three different messages (table, `SendInvoices` flow, `SendInvoicesRaw` flow) | PDF p. 75, 78, 100 |
