# Contributing to ArggonStores

Thank you for contributing to **ArggonStores**, an open-source (AGPL-3.0 + Commercial dual-licensed) grocery POS, e-commerce storefront, and neighborhood marketplace monorepo built on .NET 10 (Clean Architecture + Aspire) and Blazor WebAssembly.

## Contributor License Agreement (CLA)

Because ArggonStores is dual-licensed under [GNU AGPL-3.0](LICENSE) and a [Commercial License](COMMERCIAL-LICENSE.md), every external contributor must sign our [Contributor License Agreement (`CLA.md`)](CLA.md) before a pull request can be merged. The automated CLA bot on GitHub will guide you when you open your first pull request.

## Project Layout

The repository is a single .NET solution, `ArggonStores.slnx`, at the root — it is the source of truth for what builds and tests:

- `aspire/` — `ArggonStores.AppHost`, the Aspire orchestrator, and `ArggonStores.ServiceDefaults` (telemetry, resilience, health checks).
- `src/api/` — backend following Clean Architecture: `ArggonStores.Domain`, `ArggonStores.Application`, `ArggonStores.Infrastructure`, and `ArggonStores.Api`.
- `src/blazor/ArggonStores.Web/` — Blazor WASM frontend (POS + Storefront + Marketplace).
- `src/shared/ArggonStores.Shared/` — canonical DTOs shared by API and Blazor. Do not duplicate DTOs in frontend `Models/` folders.
- `tests/` — `ArggonStores.Api.Tests` (xUnit + WebApplicationFactory + Testcontainers PostgreSQL), `ArggonStores.Web.Tests` (bUnit + Moq), and `ArggonStores.E2E.Tests` (Playwright).
- `ArggonManager/` — maintainer specs, ADRs, engineering standards, and in-tree tracker items. `DESIGN.md` holds design tokens.
- `docs/` — end-user documentation (`docs/es-AR/` and `docs/en/`).

## Getting Started

### Prerequisites

- .NET SDK 10.0+ (pinned in `global.json`).
- Docker (required for `aspire start`, `docker compose`, and `ArggonStores.Api.Tests` via Testcontainers).
- Aspire CLI 17.0.0 (for full-stack Aspire dev) or Docker Compose (for self-hosted mode; see [`SELF_HOSTING.md`](SELF_HOSTING.md)).
- Node.js 22+ (if modifying Tailwind CSS).

You can also open this repository in **GitHub Codespaces** (`.devcontainer/devcontainer.json`).

### Build & Test

```bash
dotnet build
dotnet test --filter "Category!=E2E"
dotnet test tests/ArggonStores.Api.Tests
dotnet test tests/ArggonStores.Web.Tests
dotnet format --verify-no-changes
```

For Tailwind CSS changes (from `src/blazor/ArggonStores.Web`):

```bash
npm ci
npm run build:css
```

Enable the pre-commit hook once per clone:

```bash
git config core.hooksPath .githooks
```

## Pull Request Workflow

1. **Find or open an issue / discussion:**
   - External contributors: open a [GitHub Issue](https://github.com/Arggon/ArggonStores/issues) (bug report or feature request) or join [GitHub Discussions](https://github.com/Arggon/ArggonStores/discussions). Look for `good first issue` and `help wanted` labels.
   - Maintainers using the in-tree tracker: `arggon next --json`, `arggon update <id> --status in_progress --assignee <login>`, and `arggon branch <id>`.
2. **Branch naming:** identify the issue or work item in the branch name, using either `arggon branch <item-id>` or `{devName}/issue-<N>-<slug>`.
3. **Small, atomic PRs targeting `dev`:** feature pull requests target `dev`; releases promote `dev` to `master`. Fill out `.github/PULL_REQUEST_TEMPLATE.md`.
4. **Required checks (GitHub Rulesets + CI):**
   - `.github/workflows/ci.yml` must pass: Tailwind bundle freshness, `no-comments` check, `dotnet build`, `dotnet format --verify-no-changes`, API + Web tests, and coverage gates.
   - `.github/workflows/cla.yml` must pass (signed CLA).
   - Code owner approval (`CODEOWNERS`).

## Commit Conventions

Commits follow Conventional Commits in the imperative mood:

- `feat:` — a new feature
- `fix:` — a bug fix
- `chore:` — maintenance (dependencies, tooling, configuration)
- `docs:` — documentation only
- `test:` — tests only
- `refactor:` — a code change with no behavior change
- `perf:` — a performance improvement

Examples: `feat(api): add federated store registration`, `fix(web): link storefront directly in self-hosted mode`.

## Code Style & Rules

- **No comments in source code:** do not add comments (`//`, `/* */`, `#`, `<!-- -->`, `@* *@`) in source files; `.githooks/no-comments.py` enforces this in CI and pre-commit.
- **Line endings:** CRLF for text files (`.gitattributes` normalizes this), LF for `*.sh` scripts.
- **Formatting:** `.editorconfig` enforced by `dotnet format --verify-no-changes`.
- **Code of Conduct:** all participants must follow [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).
