# ArggonStores — Architecture

## Problem

ArggonStores is an open-source (**GNU AGPL-3.0** + [Commercial License](COMMERCIAL-LICENSE.md)) **point-of-sale (POS) + e-commerce storefront + federated neighborhood marketplace** platform built for small grocery stores and neighborhood retailers in Argentina (`es-AR`). One cloud deployment serves many stores (multi-tenant), and any store can also self-host its own instance with Docker Compose while staying discoverable in the official marketplace ([ADR-0017](docs/adr/0017-open-source-free-merchant-model.md), [ADR-0018](docs/adr/0018-self-hosted-cloud-federation.md)).

Each store owns its own catalog selection, prices (including weight-priced products sold by kg with a scale), stock, cash registers (shifts), and Mercado Pago credentials (direct-to-merchant payments with zero custody of funds).

Three user surfaces share one Blazor WebAssembly SPA:

- **POS (`PosLayout`)** — cashiers at the counter: fast item entry (barcode, quick-add, weight), guided checkout with card/cash payment, ESC/POS thermal receipt printing, shift open/close, and cash management. Responsiveness and stock correctness at the moment of sale are hard constraints.
- **Manager / Backoffice (`ManagerLayout`)** — store owners/managers: inventory, pricing and price history, product images, customers, online order fulfillment, Mercado Pago setup, cloud federation sync, and reports.
- **Public Storefront & Marketplace (`PublicLayout`)** — shoppers browsing a single store (`/storefront/{subdomain}`) or searching across neighborhood stores (`/marketplace/*`), managing cart and account, and checking out with Mercado Pago.

Hard constraints: money and stock must never drift (atomic stock deduction, optimistic concurrency on stock versions, weight merging rules), public endpoints must be rate-limited and store-isolated, and Mercado Pago webhooks must be idempotent (inbox pattern). Under ADR-0017, merchant subscriptions are disabled (`Billing:SubscriptionsEnabled = false`) and the official cloud is free for participating stores (the billing domain is retained in-tree for future B2B distributor/brand invoicing). Non-goals: multi-currency, franchise-wide consolidated billing, native mobile apps.

## Big picture

- **POS sale:** the Blazor WASM POS calls `Controllers` → an `Application` use-case/service validates stock and price → `Infrastructure` persists via EF Core / Npgsql with atomic stock deduction under optimistic concurrency → receipt/shift aggregates update and UI refreshes (polling + SignalR `OrdersHub` server push for online orders).
- **Storefront order:** public storefront endpoints apply rate limiting and store resolution → cart mutations are serialized per cart (upsert atomicity) → checkout creates the order and starts Mercado Pago payment → webhooks land in an inbox table and are processed idempotently (`WebhookEventProcessingService`), deducting stock only for paid orders.
- **Deployment modes & federation (ADR-0018):** `IDeploymentModePolicy` (`ConfiguredDeploymentModePolicy`) switches between `Cloud` (Marketplace + Storefront) and `SelfHosted` (Storefront + POS only, Marketplace routes return 404). Self-hosted instances run via [`docker-compose.yml`](docker-compose.yml) with local filesystem Data Protection keys (`DataProtection:FileSystemPath`), register with `POST /api/federation/register`, and periodically sync public catalog snapshots to `PUT /api/federation/stores/{instanceId}/catalog` via `CloudFederationSyncService` / `CloudFederationSyncCoordinator`.
- **Orchestration:** `aspire/ArggonStores.AppHost` (Aspire 17) orchestrates local development (PostgreSQL + pgAdmin + Mailpit + `ArggonStores.DbScripts` + API + Blazor Web). The official cloud runs the production Compose stack under [`compose/production/`](compose/production/) on a Linux host (ADR-0019): a Caddy edge, blue and green API and Web colours, PostgreSQL 16 and one-shot `migrate` and `backup` services, deployed over SSH by `.github/workflows/deploy.yml`. The AppHost still carries the Azure Container Apps provisioning of the previous deployment, which is being retired.

## Code map

```text
ArggonStores/
  ArggonStores.slnx                    # ROOT SOURCE OF TRUTH (12 .NET 10 projects)
  aspire/
    ArggonStores.AppHost/              # Aspire orchestrator (local dev & Azure deploy)
    ArggonStores.ServiceDefaults/      # OpenTelemetry, service discovery, health endpoints
  src/
    api/
      ArggonStores.Domain/             # Pure domain model (entities, Money, rules; zero project refs)
      ArggonStores.Application/        # Feature services/use cases, federation, billing, legal
      ArggonStores.Infrastructure/     # EF Core + Npgsql, migrations, MP/ACS/federation adapters
      ArggonStores.Api/                # Composition root, 26 controllers, SignalR hub, hosted services, Dockerfile
    blazor/
      ArggonStores.Web/                # Blazor WASM SPA (POS, Manager, Storefront, Marketplace), Tailwind v4, Dockerfile
    shared/
      ArggonStores.Shared/             # Canonical DTOs & money-formatting helpers shared by API and Web
  tests/
    ArggonStores.Api.Tests/            # xUnit + WebApplicationFactory + Testcontainers PostgreSQL
    ArggonStores.Web.Tests/            # bUnit + AngleSharp + Moq (components, contrast, CSP, SEO)
    ArggonStores.E2E.Tests/            # Playwright + AxeCore + Aspire.Hosting.Testing
  scripts/
    ArggonStores.DbScripts/            # C# + SQL DB maintenance/backfill utilities (in ArggonStores.slnx)
    ci/ db/ deploy/ tests/             # Local CI, release pre/post SQL checks, deploy gates, shell tests
  infra/                               # Azure Bicep templates (PostgreSQL Chile, ACS Email, Entra PlatformAdmin, Alerts)
  formal/                              # Python state-space model checkers (sale-void-stock, webhook-replay)
  docs/                                # Public ADRs (docs/adr/), runbooks, bilingual user/admin/API guides, legal, security
  .github/                             # CI, Release Container Images (GHCR), CodeQL, Scorecard, CLA, Dependabot
  .githooks/                           # Pre-commit hooks (git config core.hooksPath .githooks)
```

Do **not** put DTOs in Blazor `Models/` — extend `ArggonStores.Shared`.

## Boundaries and layering rules

- **Dependency direction:** `Api` → `Application` → `Domain`; `Infrastructure` implements `Application`/`Domain` abstractions and is wired in `Api`'s composition root. `Domain` references no other project.
- **Frontend isolation:** Blazor WebAssembly communicates with the API strictly through `ArggonStores.Shared` DTOs and its `Services/` clients — no server/domain types leak into the frontend.
- **Store isolation:** every store-scoped query/endpoint enforces store ownership (`[RequireStore]` / store claim); public endpoints resolve the store from URL/subdomain or order token and never trust client-supplied store IDs.
- **Platform administration:** `PlatformAdmin` is a separate Microsoft Entra group-claim authentication scheme (`PlatformAdminController`, `/api/platform-admin/*`) requiring recent step-up (`RequireRecentStepUp`), completely separate from store `Cashier`/`Manager` JWTs.
- **Central package management:** all NuGet versions live solely in `Directory.Packages.props`; `.csproj` files carry no package versions.

## Invariants

- **Stock & concurrency:** stock is deducted atomically at sale time with optimistic concurrency (`stock-version`); online orders deduct stock only upon confirmed payment. Concurrent voiding/restoration safety is checked by `formal/sale-void-stock/sale_void_stock.py`.
- **Cart atomicity:** cart upserts are atomic and serialized per cart with optimistic concurrency.
- **Webhook idempotency:** Mercado Pago webhooks are stored in an inbox table and processed idempotently (`WebhookEventProcessingService`), verified by `formal/webhook-replay/webhook_replay.py`.
- **Money formatting:** all currency display goes through shared formatting helpers in `ArggonStores.Shared` — no ad-hoc currency formatting.
- **Health checks:** `/health`, `/health/live`, and `/health/ready` remain orchestration-grade via `ArggonStores.ServiceDefaults`.
- **Design & accessibility:** WCAG 2.1 AA token contrast is enforced automatically by `tests/ArggonStores.Web.Tests/DesignTokenContrastTest.cs` against `src/blazor/ArggonStores.Web/Styles/app.css` (see [`DESIGN.md`](DESIGN.md)).
