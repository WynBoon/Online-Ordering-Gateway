# Store onboarding learnings

A running log of what went wrong (or nearly did) while bringing stores live, what
fixed it, and what we now check. Newest first. Keep it factual: what we saw, what
was confirmed (and by whom), and what is still a guess.

Related: [order-harmony-channel.md](user-manuals/order-harmony-channel.md) (onboarding
steps), [ARCHITECTURE.md §10](architecture/ARCHITECTURE.md) (open questions with POS vendors).

## Checklist we now use for a Pilot store

0. **At least 48 hours before go-live**, email Pilot deployment (deployment@pilot.co.za)
   with the store name, Dclink/siteId, our vendorId (715) and the go-live date and time.
   Ask them to deploy our vendor settings to the store and make sure the online vendor's
   waiter/user can be created. (Fire & Oak went live without this: see problems 1 and 2.)
1. Portal → store → Pilot API key → **Test connection**. Confirms the key, `vendorId` and
   `siteId` (Pilot cloud side only, it does **not** prove the till is set up).
2. Ask Pilot to confirm the **vendor settings for our vendorId are deployed to the store's
   Dclink**, and that the online vendor's **auto-created waiter/user** can be created on
   that store. Pilot does this; our key has no `VendorSettings` permission (403).
3. Check the till is online: `GET /Store/Status?storeId=<siteId>` (we have StoreStatusRead).
4. Inject a test order, then have staff **open, accept, ready and collect** it on the till,
   with Pilot support on hand. The first Accept is where Pilot creates the waiter/user.
5. On the gateway timeline, confirm `pilot.callback` events arrive for each step
   (`Received` → `Accepted` → `Ready` → `Collected`). `Received` alone only proves Pilot's
   cloud has the order, not that the till can work it.

## Future possibilities

### Close tables (settle bills) from the API

Idea: let a channel pay and close a table's bill on the Pilot till via the API
(e.g. pay-at-table), not only inject new orders. Not built, not tested.

What the Pilot spec offers (docs/reference/pilot.swagger.json); none of it is confirmed with Pilot:

| Endpoint | What it says | Permission |
|---|---|---|
| `GET /TransactionInformation/OpenTables?CashierId=` | List open tables | TransactionInfo (our key has it) |
| `GET /TransactionInformation/ByTable?table=` | Bill/transaction for a table number | TransactionInfo |
| `GET /TransactionInformation/Id?Id=` / `QrCode?QrCode=` | Bill by Pilot transaction id or slip QR code | TransactionInfo |
| `POST /VendorPayment/Add` | "Adds a payment to the Queue": `PaymentAmount`, `PilotReference` (transaction id, table number or invoice number), `PaymentReference` (our ref, used for duplicate checks), `ValidUntilUTC` | Probably Payments (our key has it); not stated |
| `POST /VendorPayment/BillClose?storeid=&transactionid=` | "Notification for Close Bill" | Not stated |

Watch out:
- `VendorPayment/Add` takes `PaymentAmount` as a **decimal in rands** (example `500`), not
  cents like `OnlineOrder/Create`. Convert explicitly.
- Payments are *queued*. We don't know how we learn whether the till applied the payment,
  or whether `BillClose` is something we call or something Pilot sends us.

Questions for Pilot before building:
1. Does `VendorPayment/Add` for the full amount close the bill, or must we also call `BillClose`?
2. How do we find out the payment was applied (callback, polling `TransactionInformation`)?
3. Which tender does the till record the payment as, and is it per vendor (vendor settings)?
4. Duplicate handling: is `PaymentReference` enforced as unique per vendor/store?
5. Does it need the online vendor's waiter/user (see Fire & Oak, problem 2)?

---

## Fire & Oak (Pilot Live, vendor 715 / site 14314), December 2026

**Outcome:** live and working end to end on 2026-12-03, after Pilot fixed problems 1 and 2.

### 1. Order on the till but would not open: "Vendor ID out of range"

- **Seen:** Order `DIR-950676` injected fine (`OnlineOrder/Create` code 0, reference
  11013899). Pilot sent a `Received` callback. On the till the order listed as Pending,
  but opening it failed with
  `[DoGetSalesOrderParams] Exception: [PilotApi.VendorGet] Vendor ID out of range`.
- **Cause (confirmed by Pilot support):** Pilot had not deployed the vendor settings for
  vendor 715 to store 14314. The till has a local vendor list, and 715 was not in it.
  The same vendor already worked on DC Test (13305), which is why our payload was not
  the suspect.
- **Fix:** Pilot deployed the vendor settings to the store.
- **Learnings:**
  - `Authorization/Token` returning vendor/store means the *API key* is registered. It
    says nothing about the *till*. Token test passing is not "store ready".
  - Vendor settings are per vendor per store (`VendorSetting {Dclink, VendorId, VendorName,
    Settings[]}`, pushed with `VendorSettings/Resend`). Only Pilot can see or change them:
    `GET /VendorSettings/Get` returns 403 for our key.
  - A `Received` callback arrives even when the till cannot open the order. Do not treat
    it as till verification.
- **Open asks to Pilot:** read-only `VendorSettings` (Get) on our key so onboarding can
  check it; which settings keys vendor 715 needs on a store.

### 2. After settings deployed: receipt prints, Accept on the till times out

- **Seen:** New order comes in and the printer prints the receipt. When staff press
  **Accept** on the POS it times out.
- **Cause (found and fixed by Pilot):** two separate problems, both on the Pilot side:
  1. When an online order is accepted, Pilot automatically creates a waiter (user) for
     the online vendor on the store. For this store it **could not create that user**.
  2. A **front-end error in the POS** itself.
- **Fix:** Pilot sorted out both from their side. Nothing changed in the gateway.
- **Learnings:**
  - Once the vendor settings are deployed, the store still needs the vendor's
    **auto-created waiter/user**. It only gets created on the first Accept, so the first
    test order is what exposes this. Make the first test order part of go-live and do
    it with Pilot available.
  - When the till fails on Accept, look at the store's Pilot setup first. Our callback
    endpoint was not involved.
- **Open asks to Pilot:** can the waiter/user for the online vendor be created when the
  vendor settings are deployed, rather than on the first Accept? Can they confirm both
  are in place before we go live?
