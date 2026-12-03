# ADR-0019: The official cloud runs on a provider-neutral Compose stack

- **Status:** Accepted
- **Date:** 2026-12-02
- **Deciders:** Gonzalo (Product Owner)
- **Scope:** Where and how the official cloud (`arggonstores.com`, `api.arggonstores.com`) runs, how releases reach it, and which Azure services the application keeps.
- **Related:** ADR-0017 (open-source free merchant model), ADR-0018 (federated self-hosting).

## Context

The official cloud ran on Azure: the API and the Web front end on Container Apps and Static Web Apps, PostgreSQL on an Azure Database for PostgreSQL flexible server, the images on Azure Container Registry, and the deploy spread over an Azure DevOps stage, the publishing model of the Aspire AppHost and thousands of lines of Azure scripts. The application itself was nearly portable, with a neutral login, SMTP email, Data Protection keys that can live on a volume, OTLP and health checks that name no provider. The coupling was elsewhere: the deployment only existed for Azure, three optional features called Azure services from the application (Communication Services mail, Data Protection in Blob Storage with keys in Key Vault, and Microsoft Entra ID authentication for PostgreSQL), and the official cloud cost about US$30 a month with the database switched off every night to save. Moving to another provider meant writing the deployment again.

The product owner asked for a deployment that is as provider-neutral as possible, so that moving away from Azure does not mean rewriting it, with whatever architecture change or refactor that takes, and that uses the resources of the server in the most economical way.

Measured while the stack was built: one running colour of the whole stack (API, Web, PostgreSQL and the edge) idles at about 210 MiB of memory, which fits the cheapest virtual servers with room to spare.

## Decision

1. **One deployment artefact for the official cloud and for self-hosting.** The official cloud is the production Compose stack under `compose/production/`: the same images and the same variable names as the self-hosting `docker-compose.yml`, plus an edge, two colours, migrations and backups. It runs on any Linux host with Docker and names no provider.
2. **One edge, two colours.** Caddy is the only service with published ports. It terminates TLS with certificates from Let's Encrypt and routes each host name to a colour. Blue and green are complete API and Web deployments that live side by side: a release is staged on the idle colour, checked on its own host names, and cut over by changing the upstreams and reloading Caddy, without downtime. The stack records the colour that was live before the last cutover, and only that colour is a rollback target: a rollback never promotes a release that was only staged, and a stage that did not pass is discarded.
3. **PostgreSQL lives in the stack, with its backups.** The database is a container of the same major version as the server it replaces, on its own volume, without a published port, with two roles: the owner, a non-superuser that runs the migrations and owns the schema, and the login of the application. A backup is a `pg_dump` in custom format plus the Data Protection keys, encrypted with `age` on the host and copied with `rclone` to any S3-compatible storage. It runs daily from a timer of the host and before every stage, `restore-verify` restores the latest one into a scratch database, and `restore` puts one back, on the same host or on a new one.
4. **Releases come from GitHub Actions over SSH.** `deploy.yml` verifies the four images of a commit of `master` by digest and by their build provenance, writes the tooling of that commit under `releases/<commit>` on the host and drives `scripts/deploy/stack.sh` there. A release stages the idle colour, applies exactly the migrations it expects, smokes the staged hosts and waits for the approval of the `production` environment before the cutover; a poller records every failed request to the live hosts while the traffic moves. A dry run changes nothing on the host and reports the migrations the release would apply.
5. **Migrations are fail-closed.** A stage applies migrations only when the release names the pending ones and the last applied one; otherwise it stops with the live colour untouched and prints both values. A rollback never reverts a migration.
6. **The Data Protection key ring is persisted and shared.** Both colours mount the same volume, so what a release protected still decrypts after a rollback or a restart. This closes the gap found in #92, where production had kept its keys only in memory.
7. **Efficiency over headroom.** Workstation GC, a bounded connection pool, chiseled images, a memory limit per service, bounded container logs and image pruning keep the stack small enough for a cheap virtual server, and the database no longer needs to be switched off at night.
8. **The application drops its optional Azure services.** Communication Services mail, Data Protection in Blob Storage and Key Vault, and the Microsoft Entra ID authentication of PostgreSQL leave the code: the SMTP transport, the key ring on a volume and password authentication work on every provider. PlatformAdmin stays, because it is an identity provider for the back office and not hosting.
9. **Azure is left in steps.** Nothing new is created there. The Azure deployment (the publishing model of the AppHost, its scripts, `azure-pipelines.yml` and `infra/`) is removed once production runs on the stack, and the Azure resources are deleted after thirty days of validation.

## Consequences

- Moving to another provider is moving a directory: install Docker, run `provision-host.sh`, restore a backup and point the DNS. The deployment does not change.
- The official cloud is a single host without high availability. That is the accepted trade-off at its current scale: a lost host is rebuilt from the last backup, and the database no longer disappears every night.
- The secrets live in the `production` environment of GitHub and, on the host, in `env/stack.env` and `env/app.env`, both `0600` and owned by the deploy user. Nothing needs root on the host after provisioning; the deploy user belongs to the `docker` group, which on that host is as much as root, so the deploy key exists only in that environment.
- Let's Encrypt has to reach the edge, so the four host names of the official cloud resolve to the host without a proxy in front. `www` is redirected to the apex at the DNS provider and never reaches the host.
- The stores that had linked Mercado Pago link it again after the migration, because the keys that protected their credentials were lost before this decision (#92).
- The Azure runbooks and the scripts they describe are retired with the code, and the alerts of `infra/monitoring` lose their destination.
