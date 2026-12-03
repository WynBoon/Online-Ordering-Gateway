# Portal UX review: Command Centre and screens (December 2026)

A walk-through of the Portal as it runs today (local, seeded data, plus the UAT
screenshots of order `DIR-950676`), compared against how best-in-class ordering and
ops products handle the same jobs, and then cut down to what we can realistically
build on what the gateway already records.

Companion to [UI-ARCHITECTURE.md](UI-ARCHITECTURE.md), which set the intent:
**exception-first, not volume-first**. This review mostly measures the screens against
that intent.

## TL;DR

1. The Command Centre has the right *pieces* (health chips, KPIs, fleet grid, live feed,
   recent orders) but is **volume-first in practice**: everything is shown at equal weight,
   and nothing tells an operator "this order needs you, now, and here is why".
2. The **order detail is the most valuable screen and the weakest**: raw cents, raw JSON,
   red/amber colours that disagree, and no actions beyond accept/decline on a held order.
3. **Webhook delivery to Order Harmony is invisible.** We record POS calls and Pilot
   callbacks as events, but outbound webhooks only exist as outbox rows
   (`DispatchedAtUtc`), so ops cannot answer "did Harmony get the status?".
4. The **store page is a long config form**, not a store health page. The things you need
   on go-live day (till verified? last order? last callback? menu synced?) are missing.
5. Visual system is MudBlazor defaults: purple app bar, **pink "secondary" text used for
   ordinary metadata** (reads as warnings), no dark mode, no density choice.

Top recommendations (detail and effort in the backlog at the end):
an **"Needs action" queue** at the top of the Command Centre, a **human order detail**
(rands, local time, clear outcome colours, grouped "POS / Callback / Webhook" lanes,
copyable payload), **webhook delivery events**, a **store health header + go-live
checklist** (the Fire & Oak lessons), and a **theme pass**.

---

## 1. What we walked

| Screen | Route | Seen |
|---|---|---|
| Command Centre | `/` | local |
| Order detail | `/orders/{ref}` | local + UAT screenshot (DIR-950676) |
| Stores list | `/stores` | local |
| Store detail (channel, Pilot connection, devices, 86, recent orders) | `/stores/{id}` | local |
| Onboarding wizard | `/stores/new` | code only |

Code: `src/Gateway.Portal/Components/**`. Theme: `MainLayout.razor` uses
`<MudThemeProvider />` with no custom theme.

## 2. Findings by screen

### 2.1 Command Centre (`CommandCentre.razor`)

What works
- Platform health chips (SQL, Service Bus, Storage, POS API) are a good, compact NOC idea.
- Fleet tiles sorted Paused → Draft → Active, colour-banded: correct exception-first order.
- Live feed merges Service Bus push with a 5 s poll, deduped by `EventId`. Solid.
- Clicking any feed row or tile drills down.

Problems
- **No "needs action" list.** The only exceptions surfaced are *Paused stores* and
  *manual-accept holds*. A failed injection (`order.injection_failed`), a `pos_failure`,
  an order stuck in Accepted with no callback, or an unmapped Pilot callback all just
  scroll past in the feed.
- **Held orders show green.** In the live feed, `order.status_changed → Received` gets a
  green chip (outcome = success), yet that order is waiting on a human. Colour means
  "the write succeeded", not "is this OK". Operators read colour as the latter.
- **"Stores needing attention" = Paused only.** A store with failing POS calls or no orders
  for hours while open is "fine".
- **KPIs are point-in-time** (orders today, 1 h success rate). UI-ARCHITECTURE asked for
  trend; there is none, and "—" for success rate when there is no traffic looks like broken.
- **Fleet tiles carry one fact** (state). No POS type, no last order age, no last error.
- **Feed rows are one long sentence** (`time — store — ref — type · detail`), truncated at
  80 chars; hard to scan; no filter, no pause, so the row you are reading moves.
- **Times** use `ToLocalTime()` of the *server* (UTC on App Service), so UAT shows UTC
  while the till shows SAST (08:21 vs 10:21 in the DIR-950676 case).
- Health is re-checked only on load/button; no "last checked" stamp.

### 2.2 Order detail (`OrderDetail.razor`, `OrderEventTimeline.razor`)

What works
- Single page with summary, items, timeline; manual-accept hold has a clear explanation
  and Accept/Decline.
- Timeline shows duration (434 ms) and full detail, including the raw Pilot callback body,
  which is what let us diagnose DIR-950676.

Problems
- **Money in cents**: "Total: 12999 cents ZAR", "PLU 2956 · 12999 cents". Should be R 129.99.
- **"Placed: 12/03/2026 08:21 UTC offset local"**: confusing label, server time zone, and an
  ambiguous date format (12/03 vs 03/12). The store has a `Timezone`; use it.
- **Missing separator**: "12999 centsMedium Rare, Fries" (price caption and modifiers run
  together).
- **Dot and chip disagree**: an `ignored` Pilot callback gets a **red** dot (not "success")
  and an **amber** chip. `ignored` here is *correct behaviour* (no regression of status)
  and should be neutral/grey with a tooltip explaining why.
- **Status chip is always primary purple**, whatever the status (Cancelled looks like
  Accepted).
- **POS order id on a held order** ("879205990" on a Received order the till "has not seen").
  It is the derived id from an earlier failed attempt; label it as such or hide it until
  the POS confirms.
- **Raw detail strings**: `posOrderId=…; code=0; message=Success; reference=…` and an
  unformatted JSON body. Needs key/value rendering and a collapsible, copyable payload.
- **No grouping**: inbound, POS call, POS callback, outbound webhook all look the same.
- **No actions** for failures: no retry injection, no "mark entered manually", no resend
  webhook, no copy order ref / POS ref.
- Pink secondary text for dates and captions (theme default) reads as an error state.
- Items lack per-line price in rands and modifier prices; no order total breakdown
  (subtotal, delivery fee, tip).
- No link to App Insights trace by `order_ref` (UI-ARCHITECTURE inventory promised it).

### 2.3 Stores list (`StoreList.razor`)

- Only Name / State (plain text, not the chip used elsewhere) / Timezone.
- Missing: POS type and environment (Pilot UAT / Live, GAAP), channel, auto-accept,
  last order, today's count, devices paired, health. No search or filter.

### 2.4 Store detail (`StoreDetail.razor` and cards)

What works
- Pause / Resume / Activate at the top right; state chip under the name.
- Pilot card resolves vendor/store and shows permissions (this is how we confirmed 715 /
  14314 and the missing `VendorSettings` permission).
- Secrets are never shown again; copy button on the location key.
- Devices and 86 cards are clear about scope ("gateway overlay only").

Problems
- **It is a config page, not a health page.** Top of page is a form. The questions on
  go-live day (is the till verified, when was the last order, last callback, last error,
  menu last synced, devices online) have no home.
- **Developer language in helper text**: "A new signing secret is written to Key Vault when
  KeyVault:Uri is set; otherwise it is stored as a literal…", "POST /Authorization/Token at
  https://…". Fine for us today, wrong for ops staff later.
- Every card has its own Save button; easy to change two cards and save one.
- Pilot environment selector (UAT / Live) is a plain dropdown on a live store. Switching a
  live store to UAT should need a confirm.
- Recent orders are at the very bottom.

### 2.5 Onboarding wizard (`StoreOnboardingWizard.razor`, code only)

- One long form with numbered headings, not a stepper; "Activate" is gated on a GAAP
  health test only. Pilot goes through the store page afterwards.
- No go-live checklist. The Fire & Oak lessons (vendor settings deployed by Pilot,
  48 h notice to Pilot deployment, test order opened and accepted on the till, Pilot
  `Accepted` callback seen) live only in `docs/onboarding-learnings.md`.

### 2.6 Cross-cutting

- **Theme**: default MudBlazor purple / pink. No brand, no dark mode (a NOC screen left on
  all day wants dark), no density toggle.
- **Status semantics are per-component** (`ChipColor` is duplicated in CommandCentre and
  OrderEventTimeline). One mapping should drive all screens.
- **Navigation**: two icon buttons in the app bar; no labels, no nav rail. Fine for 3
  pages, will not scale.
- **Mobile**: MudTable stacks with `DataLabel`, which is good; long feed rows do not.
- **Accessibility**: colour-only meaning on dots and fleet borders; chips have text, dots do not.

## 3. Market research: how the best do it

Summary of what ordering-integration and ops products publish (sources at the end).

| Job | Best-in-class pattern | Who |
|---|---|---|
| Triage the live board | **Status tabs with counts**; "needs approval" persists until handled | Toast Orders Hub |
| Show pipeline failures | **One colour + label per failure state**: Held, Sending/retrying, Sent, *Admin hold* (retries exhausted), *Entered manually*, Completed | Lunchbox |
| Find failed orders | Filter by status; failure **reason** on the order; "Order issues" report | Deliverect |
| Recover a failed order | **Release** (resend to POS) vs **Mark entered manually**, role-gated | Lunchbox; Deliverect "Retry order" only after cause fixed |
| Explain an error | **Named error codes with a next step** (POS offline → enter manually) | ChowNow Hub (Cuboh), Deliverect |
| Outbound webhooks | **Per-attempt delivery log**: status code, next retry, "Retry now" | Stripe Workbench |
| Don't lose your place | **Live / Paused feed toggle**, pin rows, saved column sets | PagerDuty Operations Console |
| Spot patterns | Alerts on **3+ consecutive failed/missed orders**, store paused/offline | Otter Live Alerts |
| Timing | Due-time / age colouring, **thresholds per store** | Toast, Square KDS |
| Store availability | **Snooze 20/40 min, until tomorrow, Busy (+prep time)**, auto-resume shown | Toast, Deliverect |
| Async honesty | Saving a change shows **queued → confirmed**, not instant | UrbanPiper Prime |
| Go-live | Checklist: connect → **test order to POS** → check print → void → publish menu → activate | Deliverect (via Lightspeed) |
| Audit | Snooze/86 report: who, what, channel, start, end; activity log of health checks | Deliverect |
| Visual | OS-following dark mode, colour-blind safe palettes | Datadog |

Evidence gaps: Otter, Olo, Chowly/Nextbite and Fresh KDS publish little UI detail;
multi-store board designs above are partly inferred.

## 4. Overlay: what we can actually have, best-in-class

Rated against what the gateway already records. **Data ready** means the Portal can build
it from existing tables (`Orders`, `OrderEvents`, `Stores`, `PosConnections`, devices,
86 overlay, outbox). **Needs data** means a backend change first.

| # | Feature | Pattern from | Data | Effort |
|---|---|---|---|---|
| 1 | **Needs-action queue** at top of Command Centre: held orders, `injection_failed`, `pos_failure`, callbacks `unmapped`/`missing_status`, Accepted > N min with no Pilot callback / device update, store paused. Each row: why, age, one-click action | Toast tabs, PagerDuty | Data ready | M |
| 2 | **One status semantics map** (`StatusVisual`): every outcome → colour + icon + plain label + "is this a problem?". `ignored`/`unchanged` = neutral; `Received` hold = amber | Lunchbox | Data ready | S |
| 3 | **Human order detail**: R 129.99, store-local time with zone (`Africa/Johannesburg`), status-coloured header, per-line prices, totals breakdown, copy buttons | all | Data ready | S |
| 4 | **Timeline lanes**: Inbound / POS / Callback / Webhook with key-value detail and a collapsible JSON payload | Stripe | Data ready (except webhook, see 6) | M |
| 5 | **Named error catalogue**: `pos_config_incomplete`, `unauthorized`, `pos_failure` + Pilot messages ("Vendor ID out of range" → "vendor not deployed to store, contact Pilot deployment") with a next step | ChowNow, Deliverect | Data ready (codes exist; text is ours) | S |
| 6 | **Webhook delivery events**: Worker writes `webhook.delivered` / `webhook.failed` (attempt, HTTP code, ms, next retry) as `OrderEvent`s; Portal shows them + **Resend** (same `event_id`, so Harmony dedupes) | Stripe | **Needs data** (Worker) | M |
| 7 | **Order recovery actions**, `GatewayAdmin` only: Retry POS injection (same deterministic `orderId`), Mark entered manually (status from the device/staff, never faked), Resend webhook | Lunchbox, Deliverect | Partly ready (accept use case exists); must honour "never fake status" | M |
| 8 | **Store health header**: POS env + ids, last order age, last POS success / error, last Pilot callback, menu last pulled, devices online, 86 count | Toast dashboard, Otter | Mostly ready (menu sync time may need storing) | M |
| 9 | **Go-live checklist** on the store: Test connection ✔, Pilot vendor deployed (manual tick, date, who), 48 h notice sent, test order injected ✔ (auto), **Pilot `Accepted` callback seen ✔ (auto)**, menu published, activated | Deliverect go-live | Data ready + a small checklist table | M |
| 10 | **Fleet tiles with more facts**: POS badge, orders today, last order age, error dot; sort by worst | Otter, NOC boards | Data ready | S |
| 11 | **Live feed controls**: Live/Paused toggle, filter by store / type / outcome, tabular columns | PagerDuty | Data ready | S |
| 12 | **Pattern alerts**: N consecutive failures per store, open store with no orders for X h in trading hours; Teams/email | Otter Live Alerts | Needs a Worker job + trading hours | L |
| 13 | **Timed pause**: Pause 20/40 min / until tomorrow with auto-resume shown | Toast, Deliverect | Needs `PausedUntilUtc` + Worker resume | M |
| 14 | **Theme pass**: brand palette (FOM), dark mode following OS + toggle, neutral secondary text, density toggle, labelled nav rail | Datadog | Data ready | S |
| 15 | **Audit view**: who paused/resumed, 86'd, accepted/declined, changed POS env | Deliverect | Partly: needs actor on events | M |
| 16 | **App Insights deep link** by `order_ref` from the order page | UI-ARCHITECTURE | Data ready (config for workspace URL) | S |
| 17 | **Kitchen timings from real events**: accepted → ready → collected durations per order (on the timeline) and per store (median today on the fleet tile), from confirmed Pilot callbacks and device events | Toast / Square ticket times | Data ready | S |

Not recommended now (we can't do them honestly yet)
- **Preparing timers on the Portal**, KDS style: Pilot's callback statuses *are* confirmed
  (`Received`, `Accepted`, `Ready`, `Collected`, on DC Test, `PilotCallbackStatus.cs`), but
  Pilot never sends a Preparing step (it jumps Accepted → Ready), so a prep timer would be
  guessing. What we *can* show honestly is **time between real events**: accepted → ready →
  collected per order and per store, from the `pilot.callback` / device events that arrived.
  (Pilot's numeric `orderStatus.statusCode` table is a separate thing and is still only
  `2 = Pending`; we don't depend on it.)
- **Menu publish/sync UI**: we pull the Pilot menu, but there is no publish flow to Harmony
  to drive.
- **Table close / pay-at-table**: see `docs/onboarding-learnings.md` future section; Pilot
  questions open.

## 5. Suggested order of work

**Status (3 Dec 2026):** quick wins built in the Portal (not yet deployed): #2 status map
(`Presentation/EventPresentation.cs`, `ToneStyle.cs`), #3 human order detail, #5 error
catalogue (`ErrorCatalogue.cs`), #10 fleet tile facts, #11 feed controls, #14 theme and
dark mode (`PortalTheme.cs`), #17 kitchen timings (`OrderStages.cs`), plus a first cut of
#1 needs-action queue. Tests: `tests/Gateway.Portal.Tests`.

1. **Quick wins (1–2 days)**: #2 status map, #3 human order detail, #5 error catalogue,
   #14 theme (incl. fixing pink captions), #10 fleet tile facts, #11 feed controls.
2. **Exception-first (≈1 week)**: #1 needs-action queue, #4 timeline lanes, #8 store
   health header, #9 go-live checklist.
3. **Closes the blind spot (≈1 week, backend)**: #6 webhook delivery events, #7 recovery
   actions, #15 actor on events.
4. **Later**: #12 pattern alerts, #13 timed pause, #16 trace link.

## Sources

- Toast Orders Hub: https://doc.toasttab.com/doc/platformguide/platformUsingOrdersHub.html
- Toast online ordering dashboard / snooze: https://doc.toasttab.com/doc/platformguide/adminOnlineOrderingDashboard.html
- Lunchbox order status workflow / admin hold: https://support.lunchbox.io/en/articles/8684431-order-status-workflow-releasing-admin-hold-orders
- Deliverect retry order: https://help.deliverect.com/en/articles/7979019-retry-an-order
- Deliverect store status API: https://developers.deliverect.com/reference/update-store-status
- Lightspeed / Deliverect go-live: https://o-series-support.lightspeedhq.com/hc/en-us/articles/31329330054299-Going-live-on-Deliverect-formerly-Lightspeed-Delivery
- ChowNow (Cuboh) POS timeout error: https://get.chownow.com/restaurant-support/pos-timeout-error/
- Stripe Workbench webhooks: https://docs.stripe.com/workbench/webhooks
- PagerDuty Operations Console: https://docs.pagerduty.com/ai-automation/aiops/operations-console
- Otter Live Alerts: https://tryotter.com/en-gb/products/live-alerts
- UrbanPiper store status: https://help.urbanpiper.com/store-manager/prime-web/managing-store-status
- Square KDS settings: https://squareup.com/help/us/en/article/7944
- Datadog dark mode: https://www.datadoghq.com/blog/introducing-datadog-darkmode
