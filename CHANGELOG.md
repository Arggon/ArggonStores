# Changelog

All notable changes to ArggonStores are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `db-scripts` image: `migrate`, `list` and `verify` commands apply the schema migrations of a Compose stack; `migrate` refuses to run until the pending and the last applied migrations match what the release expects, and never reverts.
- Web image: nginx serves the Content-Security-Policy, HSTS, `X-Robots-Tag`, cache and redirect rules pinned by the served-headers fixture of the web tests (the former `staticwebapp.config.json`), with the API origin taken from `API_BASE_URL` and extra origins from `CSP_EXTRA_ORIGINS`.
- Production Compose stack under `compose/production/`: a Caddy edge with automatic TLS, blue and green API and Web colours, PostgreSQL 16, one-shot `migrate` and `backup` services, a shared Data Protection key ring and memory limits per service.
- `arggonstores-backup` image: `pg_dump` backups encrypted with `age`, upload to any S3-compatible storage with `rclone`, and restore verification.
- Harness `scripts/tests/production-stack.test.sh` checks the stack configuration, its parity with the self-hosting base, and the rendered Caddyfile with `caddy validate`.
- `scripts/deploy/stack.sh` drives an installed stack on its host: `init`, `seed`, `plan`, `stage`, `cutover`, `rollback`, `retire`, `backup`, `restore-verify`, `doctor` and `sql`. `stage` deploys the idle colour by digest after a backup and the migrations the release expects; the edge configuration and the upstreams that record it change together, and a configuration Caddy rejects leaves the live colour untouched.
- `scripts/deploy/release.sh` runs from the release runner: it resolves the four images by digest, checks their build provenance, ships the stack tooling and the API settings over SSH, and runs the deploy smokes on the staged and on the live hosts; `poll-start` and `poll-stop` record every failed request to the live hosts while the stack changes; when the live hosts already fail before the change, as on the first cutover of a host, the failures are listed and the smokes decide.
- `scripts/deploy/provision-host.sh` prepares an Ubuntu or Debian host: Docker with the Compose plugin, bounded container logs, unattended upgrades, the stack directory, the daily backup timer, a firewall that only leaves ssh, HTTP and HTTPS open, and an ssh that answers to keys only; `--plan` prints every command without running it.
- CI job `stack` builds the four images and drives the real stack over ssh on the runner: install, stage, smokes, the first cutover and a rollback under the request poller, backup, restore verification and doctor.
- Harness `scripts/tests/stack-scripts.test.sh` checks `stack.sh`, `release.sh` and `provision-host.sh` against fake `docker`, `ssh`, `curl` and `gh`.
- `.github/workflows/deploy.yml` deploys over SSH in three modes. `dry-run` verifies the images of a commit, ships its tooling without switching to it and lists the migrations it would apply. `release` stages the idle colour, applies the migrations the run expects, smokes the staged hosts, waits for the approval of the `production` environment before the cutover, and discards the stage when it does not get there. `rollback` returns to the colour that was live before the last cutover.
- `.github/workflows/provision.yml` runs `provision-host.sh` on a fresh host over SSH and ends by checking the host as the deploy user.
- `scripts/deploy/app-env.sh` writes the settings of the `production` environment into the API settings file of the host.
- `scripts/deploy/stack.sh` gains `pending`, which lists the migrations a commit would apply without touching the stack; `discard`, which stops a staged colour that will not go live; `restore`, which puts a dump back into the database and refuses while an API is running; and `stop` and `start`, which stop and start the live colour around a restore.
- `scripts/deploy/release.sh` gains `dry-run` and `pending`, and `ship` can leave the release that `current` names in place.
- ADR-0019 and the runbook `docs/runbooks/deploy-stack.md` describe the deployment and how to operate it.
- `stack.sh restore` takes `--list`, so a dump written by another server can be restored without the entries that name its roles, and `doctor` checks that the API role can read every table and that the owner grants by default in `public`. The runbook describes how to bring such a dump.
- Harness `scripts/tests/deploy-workflow.test.sh` checks both workflows step by step.
- `scripts/deploy/release.sh fetch-backups [--max-age <hours>] <directory>` copies the backups of a host to another computer over ssh: it brings the files that are missing or changed in one stream, checks each one against the checksum that `stack.sh backup-list` reports, and fails when the newest dump is older than the given number of hours. `stack.sh` gains `backup-list` and `backup-tar`, and the runbook shows the daily timer.
- `GET` and `HEAD` on `/health/reconcile` give the verdict of the Mercado Pago order reconcile job to any monitor: 200 with `ok` or `disabled`, 503 with `alert` or `error`. The API records every finished sweep in `MercadoPagoReconcileStates` and derives `sweep_failure`, `heartbeat` and `drift` from that state, the first two inside a window of twice `Reconcile:PeriodMinutes`. `drift` holds from the third sweep in a row that found candidates, failed on at least one and reconciled none, so candidates without a failure do not raise it. `double_charge` comes from the order attention history inside the same window. The state lives in the database because two colours can run the job at once. The application role gets `SELECT`, `INSERT` and `UPDATE` on the table, and the migration `ConvergeAppRolePrivileges` grants them again when the table exists. The runbook `docs/runbooks/mp-order-reconcile.md` lists the alerts and shows how to read them.
- Third-party notices: `scripts/oss/third-party-notices.py` deterministically generates `THIRD-PARTY-NOTICES.md` from the `obj/project.assets.json` of the projects the release images carry, grouped by license and with the QuestPDF Community License called out; CI verifies the committed file with `--check`, and `NOTICE`, a QuestPDF note in the README, `COMMERCIAL-LICENSE.md` and `SELF_HOSTING.md`, plus two footer links in the public layout (`Código fuente` and `Licencias`) round up the open-source compliance pass.
- The Data Protection key ring of the Compose stack is encrypted at rest: `stack.sh init` generates a self-signed certificate for it, `stage` refuses to run on a host without one, the keys backups carry the certificate, and the runbook describes rotation and recovery.

### Changed

- The merchant agreement is published in its first final version, `2026-12-11`, which supersedes `2026-12-05-draft-5`: it describes the free service, the seller data required to list a store, the data export, the marketplace listing and the network of instances, and it no longer sets a liability cap or mentions a subscription. `/terms` drops the subscription section and the draft banner, and explains the buyer withdrawal channel.
- The consent notices and the personal data inventories of both locales describe the shopper data export and the account deletion that the product ships.
- `/privacy`, the Anexo A (DPA) and the legal documents of both locales describe the hosting in force: one Hostinger server in Campinas (Brazil), backups encrypted with `age` and kept 30 days on the server, logs kept on the server, no e-mail sending, and Data Protection keys that are not encrypted at rest. The DPA is published as version `2026-12-05-draft-6`, which supersedes `2026-11-24-draft-5`. The adoption of the Argentine model clauses with Hostinger is stated as pending. The legal texts identify the CUIT holder by name, CUIT and domicile as a natural person registered as a sole trader. The merchant agreement is published as version `2026-12-05-draft-5`, which supersedes `2026-11-14-draft-4`, and `/terms` no longer shows placeholders for the identity of the provider.
- The BOTÓN DE ARREPENTIMIENTO is served by default in every environment (the flag can still be turned off with `Storefront:WithdrawalRequestsEnabled` on the API and `Features:WithdrawalRequests:Enabled` on the Web), and a store cannot go public — marketplace signup, cloud federation registration or its published storefront — without the seller identity data the Res. SC 270/2020 obliges to show before the purchase: provider name or legal name, CUIT, address and contact email; stores that were already public without the data keep working and Mi tienda shows a non-blocking warning with the missing fields.
- `release.sh poll-start` and `poll-stop`: a request to the live hosts that gets no answer is sent again at once. When every retry answers, the `cutover` and `rollback` jobs end with a warning instead of a failure, because Caddy drops a few connections at a reload that changes the server ([caddyserver/caddy#8461](https://github.com/caddyserver/caddy/issues/8461)). An HTTP error, or a second request with no answer, still fails the job.
- API and `db-scripts` images use the `noble-chiseled-extra` base and Workstation GC (`DOTNET_gcServer=0`); the Npgsql connection pool defaults to 20 connections.
- `docker-compose.yml` trusts the Docker networks for forwarded headers, checks the API health without a shell, and limits memory and log growth per service.
- `stack.sh rollback` only returns to the colour that the last cutover recorded, and a cutover over a colour that never ran records none: a staged release is never promoted by a rollback. A stage clears that target as soon as it starts.
- CI job `stack` also exercises `pending`, the dry run, the rollbacks refused while a colour is staged, `discard`, a second `init` and a restore on the same host.
- A restore runs in one transaction: when it fails, the database is left as it was. CI job `stack` also exercises a restore with a list, a restore that fails and the checks of `doctor` on the grants.
- `CONTRIBUTING.md`, `ARCHITECTURE.md` and `README.md` point at the stack deployment.
- `scripts/deploy/app-env.sh` refuses to finish while a setting that `app.env.example` leaves blank is still blank, so a value added to the example cannot be forgotten on the environment.
- The poller of a cutover writes the exit code and the message of curl next to every request that gets no answer. It needs curl 7.75 or newer on the runner.

- The CSP, routes and fallback of the web are owned by the nginx templates and pinned by the served-headers fixture `tests/ArggonStores.Web.Tests/Fixtures/web-served-headers.json`; the parity tests compare the rendered policy without stripping anything, and the transitional `https://*.azurecontainerapps.io` wildcard left `img-src` and `connect-src`.
- `js/canonical-host.js` redirects any non-canonical origin to the canonical origin while its switch is on; the Static Web Apps default host is gone and the switch ships off.
- `scripts/deploy/post-deploy-smoke.sh` keeps the provider-neutral checks (`auth-read`, `anon-api`, `ready-mp`, `oauth-callback`, `webhook-reject`, `hsts`) without the Azure DevOps markers, and `SMOKE_SWA_FQDN` became `SMOKE_SITE_FQDN`.
- The AppHost runs local development on the plain Aspire PostgreSQL resource with the same data volume, pgAdmin and database names.
- The API and `db-scripts` authenticate to PostgreSQL with passwords only (`Aspire.Npgsql.EntityFrameworkCore.PostgreSQL` and `EnrichNpgsqlDbContext`), keeping the retry strategy, `PosDbContext` health check and Npgsql telemetry without Microsoft Entra ID database authentication.
- Data Protection persists keys solely via `DataProtection:FileSystemPath` (keeping the startup guard outside Development and Testing), and outbound transactional email supports `Off`, `Smtp` (plus `Log` in Development and Testing).
- Shopper data export and deletion cover the whole personal data set: the JSON export (schema v2) adds order payment transactions, saved carts, withdrawal requests and sessions, and deletion also anonymizes the buyer data of withdrawal requests and forgets the device fingerprints of the customer's refresh tokens.
### Removed

- Azure Communication Services email transport (`AcsEmailSender`, `AzureAcsEmailTransport`, `IAcsEmailTransport`, `Email:Provider=Acs`, `Azure.Communication.Email`, `infra/email/`, `scripts/ci/bicep-build-email.sh`, and runbooks `acs-email-setup.md` and `acs-email-deploy-pack.md`).
- Data Protection in Azure Blob Storage and Azure Key Vault (`Azure.Extensions.AspNetCore.DataProtection.Blobs`, `Azure.Extensions.AspNetCore.DataProtection.Keys`, `Azure.Identity`, `DataProtection:AzureBlobStorage`, `DataProtection:AzureKeyVault`).
- Microsoft Entra ID PostgreSQL authentication (`Aspire.Azure.Npgsql.EntityFrameworkCore.PostgreSQL`) and the AppHost parameters `azure-client-id`, `email-acs-endpoint`, `dataprotection-blob-uri` and `dataprotection-keyvault-key-id`.
- `azure-pipelines.yml`, the Azure DevOps self-hosted agent (`scripts/ci-agent/`) and the helpers only the pipeline ran (`scripts/ci/run-host-network.sh`, `host-network-sibling.Dockerfile`, `e2e-infra-monitor.sh`, `reuse-pr-result.sh`).
- The Azure Container Apps publishing model of the AppHost (the prebuilt image contract, the custom domain, the zero-percent rollout, the user-assigned identities and role assignments, the Entra administrator, `PublishAsExisting`, `AddAzureContainerAppEnvironment`) with the packages `Aspire.Hosting.Azure.PostgreSQL` and `Aspire.Hosting.Azure.AppContainers` and the publish-mode E2E tests.
- Azure Static Web Apps: `staticwebapp.config.json`, the emulator step of CI and the SWA default host of the canonical redirect.
- The scripts of the old deployment: `deploy-prod.sh`, `deploy-local.sh`, `apply-migrations.sh`, `run-release-prechecks.sh`, `api-revision-rollout.sh`, `postgres-cutover.sh`, `check-prb-app-role.sh`, `create-api-db-principal.sh`, `revoke-app-append-only.sh`, `check-table-owners.sh`, `check-run-commit.sh`, `check-run-parameters.sh`, `publish-spa.sh`, `set-canonical-origin.sh`, `lib/dayc-scan.sh` and `lib/optional-env.sh`, with their harnesses.
- The Azure-only subcommands (`db-scripts`, `revision`, `fallback-off`) of `post-deploy-smoke.sh`.
- `infra/azure-automation/`, `infra/postgres-chile/` with `scripts/ci/bicep-build-postgres-chile.sh`, and the never applied `infra/monitoring/` alert rules.
- Runbooks `migrate-before-deploy.md`, `api-revision-rollout-dev-rehearsal.md`, `757-prod-dry-run.md` and `postgres-chile-migration.md`.
- The SQL kits only the release-prechecks runner consumed (`release-prechecks.sql`, `release-postchecks.sql`, `scripts/db/dayc/`).
- The harnesses of the retired files (`apply-migrations`, `api-revision-rollout`, `run-release-prechecks`, `deploy-local`, `deploy-env-guard`, `check-table-owners`, `ci-agent-scripts`, `dotnet-heavy-shim`, `dayc-scan-parity`, `pipeline-agent-demands`, `run-host-network-image`, `ci-diff-step`, `reuse-pr-result` tests).
- Runbook `docs/runbooks/deploy-github-actions.md`, replaced by `docs/runbooks/deploy-stack.md`.

### Fixed

- The API, `db-scripts` and the design-time factory connect with `GSS Encryption Mode=Disable` when the connection string authenticates with a password and does not name the mode. Since Npgsql 10.0 the default is `Prefer`, so the first connection of every start tried GSSAPI and printed `Cannot load library libgssapi_krb5.so.2` on an image without Kerberos. A connection string that names the mode keeps its choice, which is what a database authenticated with Kerberos needs. The CI job `stack` fails when the line appears.
- The self-hosting `docker-compose.yml` started an API that refused to boot for lack of trusted proxies (`ForwardedHeaders`).
- The webhooks of Mercado Pago for the card payments of the point of sale end as processed. They went to the dead letter with `references unknown order`, because the processor only resolved orders of the storefront. A refund, a chargeback, a mediation or a partial refund of such a payment is kept in the dead letter with `Review required` and logged as `AUDIT sale-payment-reversed`: the webhook never changes the sale.
- The Web image ignored `MARKETPLACE_ENABLED` because the committed `appsettings.Production.json` overrode the generated settings, and cached the unversioned `/_framework/` files for a year.
- `db-scripts` passed `statement_timeout` to PostgreSQL as a bare number, which PostgreSQL reads in milliseconds, so a migration step that took longer than a second could be cancelled. It is now passed with its unit, in seconds.
- `release.sh` named the images with the owner of the repository as GitHub spells it, which the container registry rejects; the names are in lower case now.
- `stack.sh init` read an existing backup identity with an option that `age-keygen` does not have, so a second `init` on a host would have emptied the backup recipient.
- The sshd of the CI exercise read the configuration of the runner, which it cannot as an unprivileged user; it starts with a configuration of its own now.
- `backup`, `restore` and `restore-verify` could not run on a host that had staged nothing yet, because the backup image was never recorded before the first `stage`. `stack.sh backup-image` records it, a dry run records it for its commit, and the three commands say so while it is missing.
- The Web image answered `Referrer-Policy: same-origin`, which keeps the browser from sending the API the origin of the store, so connecting a Mercado Pago account from the store settings always failed on a site served by it: the API only starts that connection when the request carries that origin in `Origin` or `Referer`. The policy is `strict-origin` now: the origin travels and the path of the page does not.
- The release wrote the API settings of the host without `MercadoPagoApplication:AccessToken` and `PlatformMercadoPago:WebhookSecret`. With no token to name the application, the API of Mercado Pago answered 403 to the request for its authorization URL, and no account could be connected from the store settings.

### Security

- The migration `ConvergeAppRolePrivileges` leaves `arggon_app` and `PUBLIC` with the privileges the migrations define, on a database that received them any other way: a restore without its privileges followed by a manual `GRANT`, a kit applied in part, a move between hosts. It revokes `EXECUTE` on the platform functions from `PUBLIC`, takes from `arggon_app` every privilege on the schema, the tables, the columns, the sequences, the functions and the objects to come, and grants again what a fresh install has; on a database that already has that matrix it changes no entry. A test coarsens a database on purpose, applies the statements again and compares the catalog with the one of a fresh install, so it fails when a later migration grants a privilege this migration does not restore.
- The API refuses to start outside Development and Testing without a persistent Data Protection key ring.
- The production stack connects with two PostgreSQL roles of its own: `arggonstores_owner` migrates and owns the schema, `arggonstores_app` runs the API with the `arggon_app` grants only. Neither is the superuser of the instance.
- The backup container reads the Data Protection keys, which the API keeps readable by their owner only, so it runs with every capability dropped except the one that reaches them, on a read-only filesystem and without new privileges; the `age` identity stays `0400` and belongs to the deploy user, so nothing in the stack needs root on the host after `provision-host.sh`.

## [1.0.0] - 2026-12-01

### Added

- **Initial Open Source release (GNU AGPL-3.0 + Commercial dual licensing):** complete grocery POS, Backoffice, E-Commerce Storefront, and neighborhood Marketplace built on .NET 10, Aspire, and Blazor WebAssembly.
- **Federated Self-Hosting (`Deployment:Mode=SelfHosted`):** Docker Compose distribution (`docker-compose.yml`, `SELF_HOSTING.md`) with local filesystem Data Protection keys, decoupled Storefront/Marketplace feature flags, and automatic catalog/store registration against the official `arggonstores.com` cloud marketplace (ADR-0018).
- **Free-for-merchants production model:** 0 ARS/month and 0% per-sale platform commission on the official cloud (`Billing:SubscriptionsEnabled=false`, ADR-0017).
- **Multi-arch container publishing:** automated `linux/amd64` and `linux/arm64` images on GHCR (`ghcr.io/arggon/arggonstores-api` and `ghcr.io/arggon/arggonstores-web`) with SBOM and Build Provenance Attestations.
- **Product images:** sellers can attach 1–8 ordered images (PNG/JPEG/WebP, up to 2 MiB each) stored in PostgreSQL and served via immutable `/api/product-images/{id}` URLs across Storefront and POS.
- **Full GitHub Open Source governance:** CI workflow with coverage gates, CodeQL SAST, OpenSSF Scorecard, Dependabot, Contributor License Agreement (`CLA.md`), Devcontainer/Codespaces, and Security/Support/Trademarks policies.

### Fixed

- Allowed API origins in Static Web Apps `img-src` CSP so product images load cleanly in deployed environments.
