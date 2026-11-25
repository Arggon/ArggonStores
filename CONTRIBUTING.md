# Contributing to ArggonStores

Thank you for contributing to ArggonStores, a grocery POS + e-commerce monorepo
built on .NET 10 (Clean Architecture API with Aspire orchestration) and a
Blazor WASM frontend. This document is the canonical reference for
contributors: it covers the repository layout, the commands you need day to
day, and the conventions every contribution must follow.

Work is tracked **in-tree** under `ArggonManager/` as Markdown work items managed by
[`arggon`](https://github.com/Arggon/ArggonManager) (see `ArggonManager/docs/tracking.md`).
GitHub is used for **PRs only**: the open issues were imported into the
tracker (each item carries its `issue:` number), and agents never open GitHub
issues.

## Project Layout

The repository is a single .NET solution, `ArggonStores.slnx`, at the root —
it is the source of truth for what builds and tests:

- `aspire/` — `ArggonStores.AppHost`, the Aspire orchestrator, and
  `ArggonStores.ServiceDefaults` (telemetry, resilience, health checks).
- `src/api/` — the backend, following Clean Architecture:
  `ArggonStores.Domain`, `ArggonStores.Application`,
  `ArggonStores.Infrastructure`, and `ArggonStores.Api`.
- `src/blazor/ArggonStores.Web/` — the Blazor WASM frontend (POS + e-commerce).
- `src/shared/ArggonStores.Shared/` — canonical DTOs shared by the API and the
  frontend. Do not duplicate DTOs in frontend `Models/` folders.
- `tests/` — `ArggonStores.Api.Tests` (xUnit + WebApplicationFactory +
  Testcontainers PostgreSQL) and `ArggonStores.Web.Tests` (bUnit + Moq).
- `ArggonManager/` — the in-tree tracker: work items (initiatives → epics →
  stories → tasks/bugs) and product docs (`ArggonManager/docs/`: capability
  specs, engineering standards, deploy guide, runbooks, and ADRs).
  `DESIGN.md` holds the design tokens.
- `docs/` — end-user documentation and customer-facing release notes:
  `docs/es-AR/` (source of truth, voseo) and `docs/en/` (English mirror).
  Engineering material (specs, ADRs, runbooks, the board) stays in
  `ArggonManager/docs/` and `ArggonManager/`.

## Getting Started

### Prerequisites

- .NET SDK 10.0+ (pinned in `global.json`).
- Docker, required for `aspire start` (PostgreSQL and pgAdmin run as
  containers) and for the Api.Tests integration suite (Testcontainers).
- Aspire CLI (see `README.md` for the version to install).
- Node.js 22+ (only if you modify Tailwind CSS).

### Build

Build the entire solution from the repository root:

```bash
dotnet build
```

### Test

Run all test suites:

```bash
dotnet test
```

To run a single suite:

```bash
dotnet test tests/ArggonStores.Api.Tests
```

The Api.Tests integration suite runs against PostgreSQL via Testcontainers,
so a running Docker daemon is required.

### Run

Start the full stack with Aspire. Docker must be running first:

```bash
aspire start
```

This starts the PostgreSQL and pgAdmin containers, the API on port 5000, and
the Blazor frontend on port 8080 (override the POS dev port with
`Parameters__pos_http_port=<port>`, e.g. `8090`, when another local stack already
owns 8080 — see the dev POS port note in `AGENTS.md`). On first startup the API runs EF Core
migrations and seeds demo data (login `admin` / `admin123`). The Aspire
dashboard provides logs, traces, and resource state.

### Frontend CSS

Tailwind CSS is compiled with the Tailwind v4 CLI. From
`src/blazor/ArggonStores.Web`:

```bash
npm run build:css        # one-shot build
npm run watch:css        # watch mode for development
```

### Local CI

`.github/workflows/ci-local.yml` mirrors the Azure Pipelines `ci` checks for local use. It is `workflow_dispatch`-only: it never posts PR checks and never deploys, so Azure Pipelines stays the merge gate and the only prod deploy path.

With `act` (Docker required; install once with `mise use -g act@0.2.98`):

```bash
act workflow_dispatch -W .github/workflows/ci-local.yml
act workflow_dispatch -W .github/workflows/ci-local.yml --input include_e2e=true
```

Run `act` from a full clone, not an `arggon` worktree: a worktree's `.git` file points at a gitdir outside the mounted workspace, so the git-based harness checks fail with `fatal: not a git repository: (null)`.

With a local self-hosted runner, register it at repository level, set the repository variable `CI_LOCAL_RUNNER` to `self-hosted`, then dispatch with `gh workflow run ci-local.yml` (add `-f include_e2e=true` for E2E). The default run does build, API + Web tests, the coverage gate, format, the merge-harness battery, Tailwind freshness and tracker validation. E2E additionally needs Docker and Playwright Chromium; it runs directly on the host, so a local runner is the reliable way to use it.

The canonical entrypoint for a full local run is `scripts/ci/run-local-ci.sh`. It runs the same gates as Azure Pipelines — credential check, committed-seam drift, `arggon validate`, build, API + Web tests with coverlet, the inline coverage gate, `dotnet format`, the merge-harness battery and Tailwind freshness — and writes an atomic manifest keyed to the PR head SHA and tree:

```bash
scripts/ci/run-local-ci.sh --pr 148
scripts/ci/run-local-ci.sh --pr 148 --include-e2e
```

The manifest lands in `artifacts/local-ci/<head-sha>/manifest.json` (override the base directory with `--out <dir>`). It records every step's status and duration, the dotnet/Aspire/Node versions, host load and the tree SHA, plus `result=pass|fail`; any failing step means a non-zero exit and `result=fail` in the manifest. Check out the PR head on a clean tree first — a stale head or local edits fail closed before any step runs. E2E is opt-in via `--include-e2e` and still needs Docker and Playwright Chromium. You can validate a manifest with `scripts/ci/run-local-ci.sh --verify-manifest <path>`, which rejects malformed JSON, a missing result, a head/tree mismatch or a red run.

`ci-local.yml` stays dispatch-only; the shell entrypoint is the source of truth for local verification and the manifest is what the merge gate consumes.

## Workflow: from work item to PR

1. **Pick work from the tracker** — `arggon list --status todo --json` (or
   `arggon next --json`). Imported GitHub issues appear as
   `task-issue-<N>` / `bug-issue-<N>` items; closing an imported item as
   `done` closes its GitHub issue automatically.
2. **Claim the item** — `arggon update <id> --status in_progress --assignee
<your-login>`, then `arggon branch <id>` for the working branch. Branch
   names may alternatively follow `{devName}/issue-<N>-<slug>`; either way
   the item id and issue number must be identifiable. No issue, no branch.
3. **Small, atomic changes** — each PR implements one work item. Specs and
   standards live in `ArggonManager/docs/specs/` and `ArggonManager/docs/engineering.md`; write specs in
   product behavior language (Given/When/Then), in English.
4. **Open the PR early** as a draft, referencing the work item id, and work
   through `.github/PULL_REQUEST_TEMPLATE.md`.
5. **Target `dev`** — feature PRs land on `dev` (the working branch). CI
   (build, tests, `dotnet format --verify-no-changes`) gates `master`:
   changes reach it through release PRs (`dev` → `master`), so a red CI run
   blocks the release, not the feature branch.
6. **Never merge a red check** — the Tailwind bundle drift gate (`css-bundle`)
   runs on every PR that touches the Blazor web project, but this repository is
   private on a plan without branch protection/rulesets, so GitHub does not
   block the merge on it (PR #514 and #515 shipped a stale bundle that way).
   Merge with `scripts/merge-pr.sh <pr>`, which refuses a failing, cancelled or
   pending check, refuses to guess when the checks cannot be read at all, and —
   for a PR that changes `src/blazor/ArggonStores.Web/**` — refuses to proceed
   unless the `css-bundle` gate actually ran (the workflow is path-filtered, so
   on any other PR its absence is legitimate). See the merge runbook
   (`ArggonManager/docs/runbooks/merge-pr.md`).

## Commit Conventions

Commits follow the Conventional Commits specification, written in the
imperative mood, with a short summary line and an optional body:

- `feat:` — a new feature
- `fix:` — a bug fix
- `chore:` — maintenance (dependencies, tooling, configuration)
- `docs:` — documentation only
- `test:` — tests only
- `refactor:` — a code change with no behavior change
- `perf:` — a performance improvement

A scope may be added to indicate the area of the change:

- `feat(api): add pagination to product search`
- `fix(web): correct cart total on checkout`
- `docs(readme): update quick start section`

Keep commits atomic — one concern per commit — and explain why the change
was made when it is not obvious.

## Code Style & Line Endings

The `.editorconfig` at the repository root is the source of truth for style,
enforced by `dotnet format` in CI:

- **Line endings** — CRLF for all text files (`.gitattributes` handles
  normalization); LF only for shell scripts (`*.sh`).
- **Indentation** — 4 spaces (2 for XML, JSON, YAML, and props/targets
  files).
- **Trailing whitespace** — none. Files end with a final newline.
- **Encoding** — UTF-8.

Run `dotnet format` before pushing to catch style violations locally:

```bash
dotnet format
```

## Reporting bugs and requesting features

Do **not** open GitHub issues. File work in the tracker instead:

```bash
arggon create bug "Short symptom-first title" --parent <story-id>
arggon create task "Short title" --parent <story-id>
```

For bugs, include clear steps to reproduce, the expected behavior, the
actual behavior, and your environment (OS, browser, deployment
environment). For features, describe the problem you are trying to solve,
the proposed solution, and alternatives considered. Non-trivial features
start with a spec: `arggon spec new <slug>` (see `ArggonManager/docs/engineering.md`).
