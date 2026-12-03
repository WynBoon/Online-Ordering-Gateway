# Online Ordering Gateway (MOOG)

Gateway between **Order Harmony** (online ordering channel) and store POS systems (**Pilot**, **GAAP**), with an in-store tablet as status of record. .NET 10, Azure (App Service, Functions, SQL, Service Bus, Key Vault), region South Africa North.

## Commands (run from repo root, PowerShell)

- Start local SQL: `docker compose up -d sql` (sa / `Gateway_LocalDev_1`, DB `Gateway` created on first run)
- Build + test everything: `dotnet test Gateway.slnx`
- Single test project: `dotnet test tests/Gateway.Application.Tests`
- Filter: `dotnet test Gateway.slnx --filter "FullyQualifiedName~OrderStatusTransition"`
- API: `dotnet run --project src/Gateway.Api --launch-profile http` → http://localhost:5175/swagger
- Portal: `dotnet run --project src/Gateway.Portal --launch-profile http` → http://localhost:5083
- Worker: `func start` in `src/Gateway.Worker` (needs `local.settings.json` copied from `.example` + Azurite)
- New EF migration: `dotnet ef migrations add <Name> --project src/Gateway.Infrastructure --startup-project src/Gateway.Api`
- MAUI apps build only with `-p:BuildStoreDeviceMaui=true` / `-p:BuildOrderingMaui=true`; otherwise they compile as empty library stubs so CLI tests stay green.

Full runbook: [docs/LOCAL-DEV.md](docs/LOCAL-DEV.md). Seeded local location keys: `dev-local-location-key` (active), `dev-paused-location-key` (paused).

## Layout

Solution file is `Gateway.slnx` (not `.sln`). Hexagonal / ports & adapters:

- `Gateway.Domain` — canonical order/menu/status model, `OrderStatusTransition` state machine, capabilities, devices. No knowledge of GAAP/Pilot/Order Harmony HTTP shapes.
- `Gateway.Application` — ports (`IPosOrderAdapter`, `IPosMenuAdapter`, `IPosHealthAdapter`, `IChannelGateway`), repository interfaces, use cases.
- `Gateway.Adapters.OrderHarmony` — inbound `POST /orders`, `GET /menu`, `GET /health`; signed outbound webhooks.
- `Gateway.Adapters.Pilot` / `Gateway.Adapters.Gaap` — POS clients, DTOs typed from `docs/reference/*.swagger.json`.
- `Gateway.Infrastructure` — EF Core (SQL Server), repositories, Key Vault secrets, Service Bus outbox.
- `Gateway.Api` (App Service), `Gateway.Worker` (Azure Functions), `Gateway.Portal` (Blazor Server + MudBlazor).
- `StoreDevice.*` — in-store kitchen tablet (MAUI). `Ordering.*` — Order Harmony stand-in app (MAUI), not the kitchen tablet.

Design docs: [ARCHITECTURE.md](docs/architecture/ARCHITECTURE.md), [UI-ARCHITECTURE.md](docs/architecture/UI-ARCHITECTURE.md), [project-plan.md](docs/planning/project-plan.md). `docs/SCAFFOLD-SUMMARY.md` is a historical snapshot — its .NET 8 / EF 8 pin notes are obsolete (everything is now net10.0 / EF 10).

## Rules that matter

- **No POS branching in the pipeline.** Adapters resolve via keyed DI on `PosType` (`GetRequiredKeyedService<T>(connection.PosType)`) and expose capability flags. Never add `if (posType == Gaap)` to the order pipeline.
- **Never fake status.** Status only moves along the legal ladder accepted → preparing → ready → completed (cancel from any non-terminal); never regress a terminal status. GAAP polling may only emit Completed/Cancelled (`GaapStatusSynthesizer`). Preparing/Ready come from Pilot callbacks or the in-store device via `StatusSyncUseCase` / `DeviceOrderActionUseCase`.
- **Don't guess unknown external behaviour.** Unconfirmed POS fields/codes fail loudly (e.g. `pos_config_incomplete`, unmapped Pilot status codes rejected) rather than inventing values. Leave a comment pointing at ARCHITECTURE.md §10 open questions.
- **Idempotency:** inbound dedupe on `Idempotency-Key` (only 2xx replayed); every error response carries correct `retryable`. GAAP `externalTransactionId` is deterministic from `order_ref`. Outbound webhooks use stable `event_id` + `event_time`.
- **Outbox:** state changes that emit events write an `OutboxMessage` in the same save; Service Bus topic `order-events` (subs `webhook-delivery`, `portal-live-feed`).
- **Money:** Pilot prices are major units; Order Harmony uses **cents**.
- Webhook signature = lowercase hex HMAC-SHA256 of `"{timestamp}.{raw_body}"` — don't change.
- Certification tests in `Gateway.Api.CertificationTests` are `[Fact(Skip=…)]` placeholders on purpose; don't fake them into passing.
- Data is subject to POPIA (ARCHITECTURE.md §16) — don't log customer PII.

## Azure UAT environment

Resource group `Online-Order-Gateway`, subscription "First On Maslows", South Africa North, all Linux, all on **.NET 10** (tagged `ENV: DEV`).

| App | Type / plan | Runtime | URL |
|---|---|---|---|
| `MOOG-API` (`Gateway.Api`) | Web App, `plan-moog` (B1) | .NET 10 | moog-api-cehvddbad6c0f8gd.southafricanorth-01.azurewebsites.net, custom domain `moogapi.firstonmaslows.com` |
| `MOOG-Portal` (`Gateway.Portal`) | Web App, `plan-moog` (B1) | .NET 10 | moog-portal-dgbkbfanc2bdb9fv.southafricanorth-01.azurewebsites.net |
| `MOOG-Worker` (`Gateway.Worker`) | Function App, Flex Consumption, 2048 MB | dotnet-isolated 10.0 | moog-worker-dyf9hghsamadfege.southafricanorth-01.azurewebsites.net |

Health: `/healthz/live` and `/healthz/ready` (SQL only) on API and Portal — set App Service Health Check to `/healthz/ready` after deploying them. Telemetry: OpenTelemetry → App Insights in all three hosts when `APPLICATIONINSIGHTS_CONNECTION_STRING` is set; send all three to one resource. Add new spans via `GatewayTelemetry` (Gateway.Application/Diagnostics) with identifier-only tags. See docs/LOCAL-DEV.md "Health and telemetry".

## Secrets & deploy

- Never commit secrets. `local.settings.json`, user secrets, and real connection strings stay out of git. Local secret refs use `local://` → user secrets (`LocalSecrets:*`).
- UAT deploy: `scripts/Deploy-Uat.ps1` (uses `az login`, connection string from `GATEWAY_SQL_CONNECTION_STRING`). It deploys to live Azure — only run when explicitly asked.
- For Azure work, follow Azure best practices (see `.github/copilot-instructions.md`).
