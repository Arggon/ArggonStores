# ArggonStores — agent guide

## Orientation

ArggonStores is a multi-tenant POS, e-commerce and marketplace product for retail stores.
It targets .NET 11 with Clean Architecture: Domain, Application, Infrastructure and Api.
`src/api/` holds Domain/Application/Infrastructure/Api, `src/blazor/` the Blazor WebAssembly SPA, `src/shared/` the shared DTO leaf, `aspire/` the AppHost and ServiceDefaults, and `tests/` the test projects.
The SPA covers POS, Manager, Storefront and Marketplace surfaces in one Blazor WebAssembly app.
Persistence is EF Core with Npgsql (PostgreSQL); local orchestration is the Aspire AppHost in `aspire/`.
Tests use xUnit, Testcontainers, bUnit and Playwright.
Product documentation is Spanish; code identifiers are English.
Local builds may need the user SDK (`DOTNET_ROOT=$HOME/.dotnet`); the system `dotnet` may have no SDK installed.

## Non-negotiables

- Layering points inward: Api is the composition root, Infrastructure implements Application/Domain abstractions, Application depends on Domain, and Domain references no other project or infrastructure package.
- Store isolation holds on every tenant-scoped path (EF query filter, `[RequireStore]`, tenant middleware scope, background scopes); never bypass it with null-tenant or platform scope without proof.
- Money and stock invariants are owned in Domain/Application; endpoints, repositories and clients never bypass them or mutate money/stock directly.
- Central package management: package versions live only in `Directory.Packages.props`; projects reference packages without versions.
- DTOs live only in `ArggonStores.Shared` (`src/shared/`); no DTOs in Blazor `Models/`, Application, Api controllers or Infrastructure wire shapes.
- No comments in generated code; encode constraints as types, checks or tests instead of prose.
- Research under [.opencode/skills/research/dotnet-org/README.md](.opencode/skills/research/dotnet-org/README.md) is read-only evidence: cite it, do not edit it as product code.

## Skills index

Skills live in `.opencode/skills/<dir>/SKILL.md` and are loaded on demand by name.

| Skill | Use when |
|---|---|
| `dotnet-architecture` | Use when changing project layering, project references, DTO homes or composition roots. |
| `dotnet-api-endpoints` | Use when adding or changing API endpoints, error shapes, authorization or rate limiting. |
| `efcore-data-access` | Use when querying, saving, migrating or tuning EF Core and Npgsql data access. |
| `blazor-wasm` | Use when building Blazor WebAssembly components, state, HttpClient usage or JS interop. |
| `dotnet-testing` | Use when writing or running xUnit, Testcontainers, bUnit or Playwright tests. |
| `dotnet-performance` | Use when measuring or fixing performance, allocations or hot paths with evidence. |
| `dotnet-quality-gates` | Use when changing build, analyzer, format, coverage or CI quality gates. |
| `skill-authoring` | Use when creating or editing a project skill under `.opencode/skills/`. |
| `dotnet-bases` | Use when the user explicitly asks to audit a .NET project against the seven bases (B1-B7) or scaffold a greenfield .NET bases-compliant project; explicit request only, not for feature work. |

## Verify

Run `bash .opencode/skills/verify-skills.sh` to check every skill in `.opencode/skills/`.
