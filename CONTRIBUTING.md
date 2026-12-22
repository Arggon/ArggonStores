# Contributing to ArggonStores

Thank you for contributing to **ArggonStores**, an open-source (AGPL-3.0 + Commercial dual-licensed) grocery POS, e-commerce storefront, and neighborhood marketplace monorepo built on .NET 11 (Clean Architecture + Aspire) and Blazor WebAssembly.

## Contributor License Agreement (CLA)

Because ArggonStores is dual-licensed under [GNU AGPL-3.0](LICENSE) and a [Commercial License](COMMERCIAL-LICENSE.md), every external contributor must sign our [Contributor License Agreement (`CLA.md`)](CLA.md) before a pull request can be merged. The automated CLA assistant on GitHub will guide you when you open your first pull request.

## Project Layout

The repository is a single .NET solution, `ArggonStores.slnx`, at the root — it is the source of truth for what builds and tests:

- `aspire/` — `ArggonStores.AppHost`, the Aspire orchestrator, and `ArggonStores.ServiceDefaults` (telemetry, resilience, health checks).
- `src/api/` — backend following Clean Architecture: `ArggonStores.Domain`, `ArggonStores.Application`, `ArggonStores.Infrastructure`, and `ArggonStores.Api`.
- `src/blazor/ArggonStores.Web/` — Blazor WASM frontend (POS + Storefront + Marketplace).
- `src/shared/ArggonStores.Shared/` — canonical DTOs shared by API and Blazor. Do not duplicate DTOs in frontend `Models/` folders.
- `tests/` — `ArggonStores.Api.Tests` (xUnit + WebApplicationFactory + Testcontainers PostgreSQL), `ArggonStores.Web.Tests` (bUnit + Moq), and `ArggonStores.E2E.Tests` (Playwright).
- `scripts/ArggonStores.DbScripts/` — database utility and backfill project included in `ArggonStores.slnx`.
- `docs/` — user documentation, security notes, runbooks, and public ADRs (`docs/adr/`). `DESIGN.md` holds design tokens.

## Getting Started

### Prerequisites

- .NET SDK 11.0+ (pinned in `global.json`).
- Docker (required for `aspire start`, `docker compose`, and `ArggonStores.Api.Tests` via Testcontainers).
- Aspire CLI 17.0.0 (for full-stack Aspire dev) or Docker Compose (for self-hosted mode; see [`SELF_HOSTING.md`](SELF_HOSTING.md)).
- Node.js 26 (pinned in `src/blazor/ArggonStores.Web/.nvmrc`, if modifying Tailwind CSS).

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

The canonical entrypoint for a full local run (reproducing the CI build, format, tests, and harness gates with a verifiable manifest) is:

```bash
bash scripts/ci/run-local-ci.sh --pr <number> [--include-e2e]
```

It requires the checkout to be at the head of that pull request.

Enable the pre-commit hook once per clone:

```bash
git config core.hooksPath .githooks
```

## Pull Request Workflow

1. Pick an open task from the project (see [Working with the GitHub Project](#working-with-the-github-project)); `good first issue` marks tasks doable on day one. No task fits? Start a topic in [GitHub Discussions](https://github.com/Arggon/ArggonStores/discussions) first.
2. Create a topic branch from `master` (e.g., `feat/issue-123-short-slug` or `fix/issue-456-short-slug`).
3. Keep pull requests focused and atomic, targeting `master` directly as the repository's single trunk (protected by the `Protect master` ruleset). Fill out `.github/PULL_REQUEST_TEMPLATE.md`.
4. Required checks (see [`docs/runbooks/ci-github-actions.md`](docs/runbooks/ci-github-actions.md)):
   - `.github/workflows/ci.yml`, job `build-and-test` (Tailwind bundle freshness, `no-comments`, `dotnet build`, `dotnet format --verify-no-changes`, API + Web tests, coverage gates). The same workflow also runs `merge-harnesses` (the shell test battery), `e2e` (Playwright) and `stack` (the real Compose stack exercise).
   - `.github/workflows/cla.yml` (signed CLA).
   - Code owner approval (`CODEOWNERS`).

## Releases and Deploys

Production is a Docker Compose stack on a Linux host, under [`compose/production/`](compose/production/). It is deployed from GitHub Actions on demand, from `master` only: `deploy.yml` verifies the container images that CI published for the commit, stages the commit on the idle colour and waits for the approval on the `production` environment before the cutover. The procedure is in [`docs/runbooks/deploy-stack.md`](docs/runbooks/deploy-stack.md).

## Commit Conventions

Commits follow Conventional Commits in the imperative mood:

- `feat:` — a new feature
- `fix:` — a bug fix
- `chore:` — maintenance (dependencies, tooling, configuration)
- `docs:` — documentation only
- `test:` — tests only
- `refactor:` — a code change with no behavior change
- `perf:` — a performance improvement

## Code Style & Rules

- **No comments in source code:** do not add comments (`//`, `/* */`, `#`, `<!-- -->`, `@* *@`) in source files; `.githooks/no-comments.py` enforces this in CI and pre-commit.
- **Line endings:** `.gitattributes` enforces LF for `*.sh`, root markdown/config files, `.github/`, `.githooks/`, `scripts/db/**`, and legal docs (`docs/*/legal/**`, `Legal/Published/**`), and normalizes other text files to CRLF on checkout. Text files are stored with LF in the git index (`i/lf`, enforced by `scripts/ci/check-index-lf.sh`), even though checkout uses CRLF per `.gitattributes`.
- **Formatting:** `.editorconfig` enforced by `dotnet format --verify-no-changes`.
- **Code of Conduct:** all participants must follow [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).

## Working with the GitHub Project

All work is tracked in the [ArggonStores Engineering project](https://github.com/users/Arggon/projects/6): one issue per task, kept current by whoever works on it. If it is not in the project, it is not being worked on.

- **A task is small, isolated and specific.** XS (up to 2 hours) or S (up to 1 day); M (2–3 days) is the maximum and anything larger is split. One area per task, dependencies stated in the issue. Use the **Task** issue form; a task you cannot fill in completely is a Discussion topic, not a task.
- **Pick** from the *New engineer — start here* view (unassigned Starter tasks) or from the *Board* filtered by Status = Todo. Check the task's *Dependencies* line first.
- **Claim** it: assign yourself and set **Status = In Progress**.
- **Branch** for the issue: from the issue page, *Development → Create a branch* links the branch automatically; otherwise name it `feat/issue-123-short-slug` or `fix/issue-456-short-slug`.
- **Open the pull request** with `Closes #123` in the body and set **Status = In Review**. The PR then shows under *Linked pull requests* on the task.
- **Done is automatic:** merging closes the issue and the project sets **Status = Done**.
- **Blocked:** set **Status = Blocked** and leave a comment on the issue saying what it waits for and who can unblock it.
- **Keep the text true:** if the task changes shape, edit or split it instead of stretching it. The *Stale (no update in 14 days)* view lists anything left behind; empty is the goal.
