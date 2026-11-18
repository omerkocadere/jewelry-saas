# DHL API — Order Tracking phase 2

**Last Updated**: November 3, 2026 (the DHL-portal Excel is built — see Open; the API is research and decisions only)

What phase 2 of [Order Tracking](ORDER-TRACKING.md) takes from DHL, what DHL allows us, and what is
still open. Verified on tenant 6 (Eli Star, `KuyumSmartTest`) on 2026-11-02.

---

## Decisions

- **Phase 2 starts with the DHL portal's Excel export, for both channels** (decided 2026-11-03,
  replacing the earlier "web orders take ikas only"). A sample of 20 ikas-"Shipped" parcels showed 10
  returned at DHL, 2 delivered, 8 in transit; 10 of 10 ikas-"Delivered" parcels matched DHL on the same day.
- **A web order's parcel data from the DHL export is never overwritten by ikas.** ikas keeps owning the
  rest of the order. An ikas parcel is recognised by its reference `IK-<store>-<ikas order no>-<n>`; in the
  October export all 723 of them whose tracking number sits on a web order carry that order's ikas number.
- **A WhatsApp order holds no tracking number** (Eli Star: 457 of them, none with one). Its parcel is
  found by customer name and surname, city and the amount DHL collects at the door (the export has no
  phone). DHL is the truth there.
- **Each tenant brings its own DHL credentials.** Nobody gives KuyumSmart a master key (ikas has none
  either). The tenant's own DHL rep issues them; the tenant types them into KuyumSmart's settings; they
  are stored encrypted per tenant like the ikas connection (`MarketplaceConnection` + `ISecretProtector`,
  verified before saved, as `ConnectIkasCommand` does).

## What DHL's pages say

**Shipment Tracking – Unified** (developer.dhl.com, the free API):

- `GET https://api-eu.dhl.com/track/shipments?trackingNumber=…&service=ecommerce-tr`, header
  `DHL-API-Key` only (the secret is not used). Statuses seen: `pre-transit`/2, `transit`/19 (arrived at
  branch), `transit`/8 (out for delivery), `delivered`/9, `failure`/15 (undelivered, returning).
- 250 calls per day and one per 5 s per app; "not suitable for production".
- **It answers only for a number we already hold** and returns city and country, no recipient name or
  phone. It cannot do the WhatsApp matching.
- **DHL will not raise the quota for us.** The support FAQ for third-party vendors (the page shows
  "modified Fri 12 Jun" and no year) says an organisation with no direct DHL business or shipping
  account gets no increase; the users register on the developer portal themselves and share their
  access, so every tenant's own app gets its own 250 calls a day. (The upgrade form's banner says
  partners can be granted upgrades; the FAQ says no. The form was filled in and not submitted.)

**Terms:** the data is for "your own or your customers'" tracking purposes, never handed to third
parties, no advertising; delete it 30 days after delivery unless agreed otherwise; show "Delivered by
Deutsche Post DHL Group" wherever it is displayed.

**Push API:** closed to KuyumSmart's own app, open to a tenant that is a direct DHL customer (access form
`developer.dhl.com/form/access-request-shipment-tracking`; the tenant then shares its credentials).
`ecommerce-tr` supports per-shipment subscriptions. The webhook needs a valid-certificate HTTPS URL that
answers 200 within 5 s; DHL retries after 1 h and 6 h, then drops the event; payloads carry no signature.
The pages are silent on subscription expiry, the reply to `subscription.validate`, and whether a
subscribe sends the current status.

**How ikas does it:** ikas has its own DHL eCommerce app; the merchant types its **DHL online-portal
username and password** into it (support.ikas.com/tr/kargo-entegrasyonlari). It creates the barcode at
"Kargoya Hazır", shows the status on the ikas order and closes the order on delivery. We already read
that through the two-minute ikas sync. DHL eCommerce Türkiye's own customer integration (formerly MNG
Kargo) needs credentials and an IP allow-list from the customer's DHL rep, and its docs are not public.

## Open

**Done (2026-11-03): the DHL-portal Excel, both channels.** Eli Star sent three real exports; the design
is `docs/superpowers/specs/2026-11-03-order-tracking-dhl-export-design.md`, and how it works is
[ORDER-TRACKING.md → DHL'in Excel'i](ORDER-TRACKING.md#dhlin-exceli): ikas parcels tie by the ikas number
in `REFERANS NO`, WhatsApp parcels by name, province and door amount (with Kalan tahsilat for bank
transfers), the rest wait on the Kargolar page. That settled the old item "the WhatsApp matching needs a
real export". It needs no DHL credentials, so none of the items below blocks it.

**Still open, for DHL's API:**

1. **The shape of a tenant's credentials** — portal user/password or separate API keys — until the rep's
   docs arrive. Ask Eli Star to put to its DHL rep: the customer-integration docs ikas uses, a shipment
   list by date range (tracking number, recipient name, phone, city/district), the IP allow-list rules,
   and whether DHL has a software-partner programme.
2. **The 30-day rule** shapes what the database keeps of a delivered parcel. It binds data taken through
   the API; the Excel parcels (`DhlParcels`) are the tenant's own export and are kept today without a limit.
   Decide whether the API's parcels may land in the same table.
3. Then a design document (`docs/superpowers/specs/…-design.md`) and a plan for the API; no code before
   that.

Related: [ORDER-TRACKING.md](ORDER-TRACKING.md) ("DHL's Excel matched to WhatsApp orders (phase 2)").
