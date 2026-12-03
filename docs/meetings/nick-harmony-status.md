# Note for Nick (Order Harmony)

No secrets, no webhook HMAC. DC Test stays the shared UAT auto-accept store.

## What is live on UAT

- Base URL: `https://moog-api-cehvddbad6c0f8gd.southafricanorth-01.azurewebsites.net`
- Bearer location key, `GET /health`, `GET /menu`, `POST /orders` + idempotency.
- Signed status webhooks to their Moog/Supabase URL (`X-OH-Timestamp` / `X-OH-Signature`). They confirmed receipt.

## What we are building next (channel contract)

- **Auto-accept stores:** 201 + `accepted` webhook after POS create (today). Cert store stays on this path.
- **Manual-accept stores:** 201 within 10s **without** `pos_order_id`; **no `accepted` webhook until staff Accept** (then POS create). Decline → `cancelled` + `merchant_rejected`. Confirm this delayed first `accepted` is OK on a non-cert location.
- **86:** tablet page; we push availability within 30s; `GET /menu` omits 86’d `external_id`s; `POST /orders` with an 86’d PLU is **404** `unknown_plu`. Not till-native 86. Portal can clear a flag.
- Production OH should keep using **webhooks**, not `GET /orders` (stand-in may show internal `received`).

Harmony’s public statuses stay `accepted | preparing | ready | completed | cancelled`. We will never webhook `received`.

## What we need from him

Yes/no on delayed `accepted` for a non-cert location; then the 14 sandbox scenarios on the auto-accept store (86 last).

After each slice we will ping with a one-liner: workflow (webhook timing), 86 (menu + availability webhook), then cert booking.
