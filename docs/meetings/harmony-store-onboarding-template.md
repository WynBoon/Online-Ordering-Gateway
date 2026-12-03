# Store onboarding — send to Order Harmony

Fill the blanks from the portal store page, then send the message below. The location key and signing secret are the only secrets in it. Send them on the channel you already use with Harmony.

Do this before you send:

- Store is **Active**. Draft or paused stores reject orders.
- POS is **Pilot UAT** or **Pilot Live**, and **Test connection** succeeded.
- You have the location key (Generate on **Onboard a store**, or the store page) and the signing secret saved on that store.

---

**Subject:** Store onboarding — {{STORE_NAME}}

Hello,

Please connect this store to our ordering gateway.

| | |
|---|---|
| Store | {{STORE_NAME}} |
| API base URL | `https://moog-api-cehvddbad6c0f8gd.southafricanorth-01.azurewebsites.net` |
| Location key | `{{LOCATION_KEY}}` |
| Signing secret | `{{SIGNING_SECRET}}` |
| Accept mode | {{Auto-accept / Manual accept}} |

Send the location key as `Authorization: Bearer {{LOCATION_KEY}}`. There is no URL prefix.

| Call | What to expect |
|---|---|
| `GET /health` | **200** `{ "status": "ok" }` when the till answers |
| `GET /menu` | Categories and products. `external_id` is the till PLU. Use those ids on the order |
| `POST /orders` | **201** within 10 seconds. Send `Idempotency-Key`. Money is integer cents. Times are UTC |

**Auto-accept:** the 201 includes `pos_order_id`, and the first webhook is `accepted` as soon as the till ticket exists.

**Manual accept:** the 201 has `pos_order_id: null`. There is no `accepted` webhook until the store taps Accept. Decline sends `cancelled` with reason `merchant_rejected`. The till has no ticket until Accept.

Status webhooks are `POST` to the webhook URL you give us. Body statuses are only `accepted`, `preparing`, `ready`, `completed`, `cancelled`. We never send `received`. Verify:

- `X-OH-Timestamp`: unix seconds
- `X-OH-Signature`: lowercase hex HMAC-SHA256 of `{timestamp}.{raw body}` using this location’s signing secret
- Check the raw body bytes. Dedupe on `event_id`

An 86’d item is omitted from the next `GET /menu`, and we also `POST` `item.availability_changed` to the same webhook URL. A later order that still contains that PLU is **404** `unknown_plu` and must not be retried.

Please reply with:

1. The webhook URL for this location.
2. Confirmation the location key is saved on your side.
3. The result of `GET /health` and `GET /menu`.

We will save the webhook URL on the store before you send a live order. A repeat `POST /orders` must use the same `Idempotency-Key` so it does not create a second ticket.
