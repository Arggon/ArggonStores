# ADR-0018: Federated Self-Hosting (Storefront without local Marketplace + Official Cloud Registration)

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Gonzalo (Product Owner)
- **Scope:** Deployment modes (`Cloud` vs `SelfHosted`), decoupling Storefront from Marketplace, and the open self-hosted-to-cloud registration/sync protocol.
- **Related:** ADR-0010 (shared catalog), ADR-0014 (product images), ADR-0017 (open-source free merchant model).

## Context

Self-hosted deployments let stores run their own POS, backoffice, and online storefront (e-commerce) on their own infrastructure without consuming compute or database capacity on the official Azure cloud. However:

1. A single self-hosted store does **not** need a local multi-store Marketplace (`/marketplace/*`, `/api/marketplace/*`), while it **does** need its own Storefront (`/storefront/{subdomain}`). Previously, `Storefront.razor` carried `[MarketplaceRoute]`, coupling both surfaces under a single `Features:Marketplace:Enabled` flag.
2. For ArggonStores' network-driven monetization (ADR-0017) to include self-hosted stores, self-hosted instances must register their store with the official cloud (`api.arggonstores.com`) so shoppers searching the official Marketplace discover both cloud-hosted and self-hosted stores, while self-hosted stores receive free organic traffic and shared master catalog metadata (ADR-0010).

## Decision

1. **Explicit deployment mode & decoupled feature flags:**
   - Introduce `DeploymentMode` and `IDeploymentModePolicy` / `ConfiguredDeploymentModePolicy` (`Deployment:Mode` = `Cloud` | `SelfHosted`, `Features:Marketplace:Enabled`, `Features:Storefront:Enabled`).
   - In `SelfHosted` mode, `MarketplaceEnabled` defaults to `false` and `StorefrontEnabled` defaults to `true`.
   - `GET /api/config/features` exposes `marketplaceEnabled`, `storefrontEnabled`, and `deploymentMode` so Blazor WASM derives its routing/navigation state from the API.
   - `Storefront.razor` is decoupled from `[MarketplaceRoute]` and uses `[StorefrontRoute]`; `ManagerLayout.razor` links directly to `/storefront/{subdomain}` when `IsStorefrontEnabled` is true and `IsMarketplaceEnabled` is false; `MarketplaceController` returns `404` when Marketplace is disabled.
2. **Federated Registration & Catalog Sync Protocol (`Self-Hosted → Official Cloud`):**
   - **Cloud endpoints (`FederationController`, `/api/federation/*`, enabled only when Marketplace is enabled):**
     - `POST /api/federation/register`: validates `PublicStorefrontUrl` (HTTPS/HTTP rules + SSRF protection against private/loopback IPs unless explicitly allowed for local testing), upserts a `FederatedStore` row, and issues an `InstanceId` + secret `ApiKey` (stored as SHA-256 hash on the cloud).
     - `PUT /api/federation/stores/{instanceId}/catalog`: authenticates via `X-Federation-Key` (constant-time hash comparison), updates heartbeat and public `FederatedCatalogItem` availability snapshot. The body carries `schemaVersion` (1 today). The response carries `storedSections`, the sections the cloud saved, and a sender records a sync as confirmed only when the receipt names every section it sent.
     - `GET /api/federation/catalog/master`: returns shared master catalog entries (`Product` master fields + barcode + image URLs) for self-hosted enrichment.
   - **Marketplace integration (`MarketplaceSearchService` & `PublicController`):**
     - Active federated stores (recent heartbeat) appear alongside cloud stores in product search and store listings, carrying `IsFederated = true` and `ExternalStorefrontUrl` so buyers navigate directly to the merchant's self-hosted storefront.
   - **Self-hosted client & resilience:**
     - `CloudFederationOptions` configures `Endpoint` (default `https://api.arggonstores.com`), `PublicStorefrontUrl`, and `SyncIntervalMinutes`.
     - `CloudFederationSyncCoordinator` handles registration and catalog synchronization (invoked periodically by `CloudFederationSyncService` and on-demand via `POST /api/federation/sync`), storing `FederationInstanceId` and encrypted `FederationApiKeyEncrypted` on `StoreSettings` via `IStoreCredentialProtector`.
     - `CloudFederationSyncService` runs in the background to push public catalog snapshots/heartbeats. If the cloud endpoint is unreachable, POS and local storefront continue operating offline without interruption and retry automatically.
3. **Self-hosted packaging without Azure dependencies:**
   - `DataProtection:FileSystemPath` persists Data Protection keys to a local volume when Azure Blob/Key Vault are not configured.
   - `docker-compose.yml` + Dockerfiles (`src/api/ArggonStores.Api/Dockerfile`, `src/blazor/ArggonStores.Web/Dockerfile`) ship with `Deployment__Mode=SelfHosted`, `Features__Marketplace__Enabled=false`, `Features__Storefront__Enabled=true`, and `CloudFederation__Endpoint=https://api.arggonstores.com`.

## Consequences

- Self-hosted stores get a clean POS + E-Commerce experience without an empty local marketplace, while automatically joining the official ArggonStores marketplace network.
- Cloud infrastructure cost scales sub-linearly because high-volume self-hosted merchants offload POS/storefront traffic onto their own hardware while still expanding ArggonStores' marketplace reach.
- Local POS operations never hard-depend on cloud connectivity.
