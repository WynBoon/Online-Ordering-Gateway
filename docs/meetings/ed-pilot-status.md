# Note for Ed (Dawsonscreek / Pilot)

No secrets. DC Test stays the shared UAT store.

## What is live on UAT

- Harmony can inject through the gateway onto his Pilot till (menu, health, `POST /orders`).
- Kitchen status after **accepted** is still the in-store tablet (and Pilot callback when wired).
- Status webhooks back to Harmony are delivering (Worker on .NET 10 / Flex).

## What we are building next (his till behaviour)

- **Auto-accept (default, DC Test):** unchanged — order hits the till as soon as Harmony POSTs.
- **Manual accept (optional per store):** order waits on the tablet; **only Accept** calls Pilot `OnlineOrder/Create`. His till will not see held orders.
- **86:** tablet flags a PLU out of stock on **our** gateway overlay. We do **not** write stock into Pilot until they have an API for that. His menu on the till is unchanged; Harmony’s `GET /menu` will hide 86’d PLUs.

## What we need from him

Keep the QA till (vendor 715 / store 13305) up for cert; one more inject after we ship workflow to confirm auto-accept still lands a ticket.

After each slice we will ping with a one-liner: channel card (internal), workflow (till + webhook timing), 86 (Harmony menu only), then cert booking.
