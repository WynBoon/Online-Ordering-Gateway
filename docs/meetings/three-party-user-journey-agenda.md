# Three-party session — user journeys and use-case ownership

**Who:** Wyndham (gateway), Nick (Order Harmony), Ed (Pilot / Dawsonscreek).
**Purpose:** Initial UAT is done and accepted. This session walks each journey the way a guest, a store, and a till live it, and confirms every use case has an owner and an agreed outcome.
**Length:** 75 minutes.
**Shared store:** DC Test stays the UAT auto-accept store (Pilot vendor 715 / store 13305). No secrets, no webhook HMAC, no key exchange on this call.

We are not re-testing the integration and we are not designing GAAP.

---

## How to run it

For each journey, one person narrates their side and the other two say what they actually see. Stop only to write down a gap, an owner, or a yes/no. Fill the scorecard at the end before anyone leaves.

**Already settled — do not reopen**

- Harmony injects through the gateway onto the Pilot QA till (menu, health, `POST /orders`, idempotency).
- Signed status webhooks are delivering. Harmony’s public statuses stay `accepted | preparing | ready | completed | cancelled`.
- The gateway never webhooks `received`.
- The in-store tablet is the status of record for preparing, ready, and completed. The till prints the ticket. The tablet does not print.
- 86 is a gateway overlay. It is not written into Pilot. The till menu does not change.

**The path, in one line**

Guest orders on Harmony → Harmony calls the gateway → the gateway creates the Pilot ticket (or holds it) → the kitchen moves status on the tablet → the gateway webhooks Harmony → the guest sees the update.

---

## 1. Frame (5 min)

Wyndham draws the path above and names the three screens everyone should keep in mind:

| Screen | Who watches it | What “done” looks like |
|---|---|---|
| Guest tracker | Nick | Status the customer is shown, and when |
| Tablet board | Wyndham | What kitchen staff tap |
| Pilot till | Ed | Whether a ticket exists, and what it prints |

Agree the rule for the rest of the call: if a step has no owner, it is unmanaged.

---

## 2. Journey A — guest orders, kitchen makes it, guest collects (20 min)

**Default store behaviour: auto-accept.** This is DC Test and the certification store. The order hits the till as soon as Harmony posts it.

Walk one pickup order, then say what changes for delivery.

| Step | Guest (Nick) | Gateway (Wyndham) | Till (Ed) |
|---|---|---|---|
| Browses | Sees the live menu | `GET /menu` — `external_id` **is** the till PLU | Menu source of truth |
| Pays and places | Order confirmed on Harmony | `POST /orders` returns **201** with `pos_order_id` inside 10s | Ticket appears immediately |
| Accepted | Tracker shows accepted | `accepted` webhook after Pilot create succeeds | Ticket is already there |
| In the kitchen | preparing, then ready | Tablet: Start preparing → Mark ready. Each step is a webhook | Ticket stays on the till; tablet does not print |
| Handed over | completed | Tablet: Handed over → `completed` (terminal) | Staff close the ticket on the till themselves |

**Confirm out loud**

- Pickup needs no address. Delivery needs `delivery_address.line1`. In-house is the third type. Ed: do those three print as distinct tickets (`Collect` / `Delivery` / `Inhouse`)?
- Nick: what does the guest see between “order placed” and the first `accepted` webhook on an auto-accept store? On this path those two moments are the same call.
- A duplicate `POST` with the same `Idempotency-Key` returns the same 201 and must not create a second ticket or a second charge.
- Running late on the tablet bumps the promise time. It does not send a new status.

**Use cases this journey closes:** happy-path delivery, pickup, stable menu IDs, duplicate injection, full status round-trip.

**Decision:** auto-accept is the default for certification and for the first live site. Manual-accept is opt-in per store, covered next.

---

## 3. Journey B — the store must accept before the till sees the order (15 min)

**Only for a store that opts into manual accept.** Not DC Test. Not the certification store.

| Step | What happens |
|---|---|
| Guest places | Harmony still gets **201 within 10s**, but `pos_order_id` is null |
| Before staff act | No `accepted` webhook. Harmony must not show accepted. The till has **no ticket** |
| Staff tap Accept | Gateway calls Pilot `OnlineOrder/Create`, then webhooks `accepted`. The ticket appears on the till only now |
| Staff tap Decline | Webhook `cancelled` with reason `merchant_rejected`. Nothing was sent to the till |

**Decisions (yes/no, owners)**

1. **Nick:** a delayed first `accepted` is acceptable on a non-cert location. What does the guest see in the gap — “sent to the store” or nothing?
2. **Ed:** a held order must not appear on his till. Confirm that is operationally fine, because the kitchen ticket does not exist until Accept.
3. **Who trains the store** that Accept is what creates the till ticket. If they never tap it, the guest is waiting and the kitchen has no docket.

---

## 4. Journey C — the order cannot be fulfilled (10 min)

Two different moments. Do not treat them as one.

**Before the till has a ticket (manual accept only)**

Decline on the tablet. Harmony gets `cancelled` / `merchant_rejected`. Ed has nothing to void.

**After the ticket is on the till (auto-accept, or after Accept)**

Cancel on the tablet webhooks Harmony (`cancelled` plus a reason: out of stock, store closed, merchant rejected, customer request, other). **The gateway does not void the Pilot ticket.** Someone in the store has to void or ignore that docket on the till.

**Not built**

Harmony cannot push a guest cancellation into the gateway. There is no inbound cancel on the channel API.

**Decisions**

- Ed: when Harmony says cancelled, what should till staff do with the ticket that is already printing?
- Nick: if the guest cancels in Harmony after injection, is that in scope for v1? If yes, who tells the store and the till? If no, record it as unmanaged and out of v1.
- Who tells the guest they will be refunded, and on which system that refund actually happens? The gateway does not take payment and does not refund.

---

## 5. Journey D — an item runs out (86) (10 min)

Kitchen flags a PLU on the tablet **Out of stock** page (or the portal clears it). This is not an 86 on the Pilot till.

| Within 30 seconds | What the other side sees |
|---|---|
| Harmony | Availability webhook. Next `GET /menu` **omits** that `external_id`, so the guest cannot order it |
| A stale order that still contains the PLU | **404** `unknown_plu`, not retryable. It is not injected and not held |
| Pilot till | Menu unchanged. Staff can still sell the item in store |

**Decisions**

- Nick: Harmony will drop or hide the item from the guest menu off that webhook, and will not keep retrying a 404.
- Ed: store staff understand the till can still ring an item the online menu has hidden. We will not write stock into Pilot until Pilot has an API for it.
- Who puts the item back (tablet versus portal), and who checks the guest menu actually updated.

---

## 6. Journey E — the order never starts (10 min)

These are the cases where the guest does not get a ticket. Nick owns what the guest is told. Ed owns whether the till should have stayed quiet.

| Situation | Gateway response | Retry? | Till ticket? |
|---|---|---|---|
| Unknown PLU | **404** `unknown_plu` | No | No |
| Store paused, draft, or deactivated | **409** `store_not_active` | No | No |
| Store closed (hours) | **409** `store_closed` is reserved — not fully wired | — | — |
| Till offline or timeout | **503**, `retryable: true` | Yes, same idempotency key, up to Harmony’s 5 retries | Only if a later attempt succeeds |
| Bad webhook signature | Harmony rejects; we re-sign and retry | Delivery retry, not a new order | Unaffected |

**Decisions**

- Nick: a non-retryable 404/409 must not auto-pause the location. A retryable 503 may, after his retry budget.
- Ed: keep the QA till up for certification. One more inject after workflow ships, to confirm auto-accept still lands a ticket.
- Scheduled orders: the gateway accepts `scheduled_for`, but whether the till holds and fires later is Pilot’s behaviour. Ed states what the kitchen actually sees today. If the till fires immediately, say so — do not leave the guest promise and the kitchen docket implying different times.
- Multi-brand: Ed confirms whether `brand_name` prints on the ticket. If it does not, scenario 14 is unmanaged.

---

## 7. Close — scorecard and next booking (5 min)

Read the scorecard. Anything still blank is unmanaged and gets an owner and a date before the call ends.

| # | Use case | Guest sees | Store / tablet sees | Till sees | Owner | Managed? |
|---|---|---|---|---|---|---|
| 1 | Happy-path delivery | | | | | |
| 2 | Pickup, no address | | | | | |
| 3 | Scheduled order | | | | | |
| 4 | Duplicate injection | | | | | |
| 5 | Unknown PLU | | | | | |
| 6 | Modifier min/max | | | | | |
| 7 | Store closed / paused | | | | | |
| 8 | Till offline, then retry | | | | | |
| 9 | Accepted → preparing → ready → completed | | | | | |
| 10 | Store cancels after the ticket exists | | | | | |
| 11 | Menu pull, stable PLUs | | | | | |
| 12 | 86 within 30s | | | | | |
| 13 | Bad webhook signature | | | | | |
| 14 | Multi-brand name on the ticket | | | | | |
| — | Manual accept, then Accept | | | | | |
| — | Decline before any till ticket | | | | | |
| — | Guest cancels in Harmony | | | | | |
| — | Refund | | | | | |

**Leave with**

- Nick’s yes/no on delayed `accepted` for a non-cert location.
- Ed’s confirmation that held orders never hit the till, and what staff do with a ticket after a later cancel.
- A booked run of the 14 sandbox scenarios on the **auto-accept** store (86 last). Manual accept is a separate demo, not a substitute for scenario 1.
- A named owner for each row that is not yet managed.

**Explicitly out of this session:** GAAP, order amend, writing 86 into Pilot, and payment or refund inside the gateway.
