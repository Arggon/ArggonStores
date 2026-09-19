---
playbook_id: dotnet
version: 10.0 (SDK pin 10.0.100)
researched: 2026-09-16
status: current
---

# dotnet playbook (dotnet)

Technology playbook: the chosen version and the current best practices for
.NET in ArggonStores-am. Research date: **2026-09-16**. Sources are dated
inline; re-verify via `arggon playbook status` (stale after 90 days).

## Setup

- **Target framework**: `net10.0` — .NET 10 is the current **LTS** (shipped
  2025-11-11, supported until 2028-11-14; [release
  announcement](https://github.com/dotnet/core/discussions/10157), accessed
  2026-09-16).
- **SDK pin**: `10.0.100` with `rollForward: latestMinor` in `global.json`.
  Latest 10.0 patch at research time: **10.0.12** (2026-09-08 servicing
  release; [Microsoft DevBlog](https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-september-2026-servicing-updates/),
  accessed 2026-09-16). Local machines may run any 10.0.1xx minor-later SDK.
- **Central package management**: all `PackageVersion` entries live in
  `Directory.Packages.props`; csproj `<PackageReference>` elements carry **no
  versions**. Key pins at research time: EF Core `10.0.11`,
  `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.1`, Aspire `13.5.0`.
- Install: <https://dotnet.microsoft.com/en-us/download/dotnet/10.0>
  (accessed 2026-09-16). `dotnet-ef` is pinned in `.config/dotnet-tools.json`
  (`10.0.11`; install via `dotnet tool restore`) — keep it aligned with the
  EF Core line in `Directory.Packages.props`, bumping both together. Inside
  the repo the manifest tool shadows any global install; a global install
  only serves runs outside the repo tree.

## Conventions

- **Clean Architecture layering** (see `ARCHITECTURE.md`): `Domain` ←
  `Application` ← (`Infrastructure`, `Api`); the composition root is
  `Api`'s `Program.cs`. `Domain` references nothing.
- **Aspire orchestration**: `aspire/ArggonStores.AppHost` wires Postgres as
  `AddAzurePostgresFlexibleServer("postgres").RunAsContainer(...)` — never
  remove `RunAsContainer()` (deploy would provision real Azure
  infrastructure). The connection string is injected as
  `ConnectionStrings__DefaultConnection` (not Aspire's default name).
  `EnrichAzureNpgsqlDbContext` adds Entra auth only when the connection
  string carries no credentials.
- **Errors**: application-facing failures flow as `Result`-style error
  values; global exception handling middleware at the `Api` edge (specs:
  `result-error-handling`, `api-exception`, `controller-error-handling` in
  `docs/specs/`).
- **Config**: options-bound configuration sections; demo-data seeding
  guarded by `Database:AutoMigrate`/`Database:SeedData` and skipped in the
  `Testing` environment.

## Testing

- **Integration**: `tests/ArggonStores.Api.Tests` — xUnit +
  `WebApplicationFactory` + **Testcontainers PostgreSQL** (requires a
  running Docker daemon; Testcontainers connects to it). The factory sets
  the `Testing` environment, which disables auto-migrate/seed.
- **Unit**: `Application` services tested against repository/service
  abstractions (specs: `application-dependency-isolation`,
  `application-service-unit-tests`).
- **Coverage**: gated via `coverlet.runsettings`; CI fails under threshold
  (spec: `coverage-gating`).
- Run: `dotnet test` (root) or `dotnet test tests/ArggonStores.Api.Tests`.

## Security

- **Patch cadence**: Patch Tuesday servicing releases monthly; apply the
  latest 10.0.x SDK/runtime regularly (2026-09-08 was the last at research
  time — [DevBlog](https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-september-2026-servicing-updates/)).
- .NET 8/9 reach **end of support 2026-11-10** — do not downgrade targets
  ([support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core),
  accessed 2026-09-16).
- JWT secrets and MercadoPago credentials live in AppHost user-secrets (id
  `aspire-arggonstores`), never in source; production uses GitHub
  `production`-scoped secrets via OIDC.

## Upgrade policy

Re-research when `arggon playbook status` flags this file stale (90 days),
or before any .NET major/minor adoption. Next-version policy: stay on the
current LTS; adopt new SDK feature bands via `global.json` `rollForward`.
After re-research, update the pins above and run
`arggon playbook refresh dotnet --version <v>`.
