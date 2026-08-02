# Contributing to ArggonStores

Thank you for contributing to ArggonStores, a grocery POS + e-commerce monorepo
built on .NET 10 (Clean Architecture API with Aspire orchestration) and a
Blazor WASM frontend. This document is the canonical reference for
contributors: it covers the repository layout, the commands you need day to
day, and the conventions every contribution must follow. All work is tracked
through GitHub issues, and every change goes through an OpenSpec change
proposal before implementation.

## Project Layout

The repository is a single .NET solution, `ArggonStores.slnx`, at the root,
plus a few top-level directories:

- `aspire/` — `ArggonStores.AppHost`, the Aspire orchestrator, and
  `ArggonStores.ServiceDefaults` (telemetry, resilience, health checks).
- `src/api/` — the backend, following Clean Architecture:
  `ArggonStores.Domain`, `ArggonStores.Application`,
  `ArggonStores.Infrastructure`, and `ArggonStores.Api`.
- `src/blazor/ArggonStores.Web/` — the Blazor WASM frontend (POS + e-commerce).
- `src/shared/ArggonStores.Shared/` — canonical DTOs shared by the API and the
  frontend. Do not duplicate DTOs in frontend `Models/` folders.
- `tests/` — `ArggonStores.Api.Tests` (xUnit + WebApplicationFactory + EF
  InMemory) and `ArggonStores.Web.Tests` (bUnit + Moq).
- `openspec/` — OpenSpec specs and change proposals. Every feature or fix is
  proposed here and implemented through the OpenSpec change lifecycle.

The root `ArggonStores.slnx` is the source of truth for what builds and tests.
See `README.md` for the full project overview, prerequisites, and environment
setup.

## Getting Started

### Prerequisites

- .NET SDK 10.0+ (pinned in `global.json`).
- Docker, required for `aspire start` (PostgreSQL and pgAdmin run as
  containers).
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

### Run

Start the full stack with Aspire. Docker must be running first:

```bash
aspire start
```

This starts the PostgreSQL and pgAdmin containers, the API on port 5000, and
the Blazor frontend on port 8080. On first startup the API runs EF Core
migrations and seeds demo data (login `admin` / `admin123`). The Aspire
dashboard provides logs, traces, and resource state.

### Frontend CSS

Tailwind CSS is compiled with the Tailwind v4 CLI. From
`src/blazor/ArggonStores.Web`:

```bash
npm run build:css        # one-shot build
npm run watch:css        # watch mode for development
```

## Branch Naming

Branch names follow a mandatory convention:

```
{devName}/issue-<N>-<slug>
```

- `devName` — your developer name or handle, e.g. `arggon`.
- `<N>` — the GitHub issue number the work implements.
- `<slug>` — a short, descriptive, hyphen-separated slug for the work.

All work must reference a GitHub issue: no issue, no branch. The issue's tag
(feature, fix, redesign, and so on) never goes in the branch name — the issue
number is the single source of truth for what the change is. Branches stay
small, focused on one issue, and short-lived.

Example: `arggon/issue-117-add-community-health-files`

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

Each commit should map to a logical unit of the change. Keep commits atomic —
one concern per commit — and explain why the change was made when it is not
obvious. The commits for a change land together in a single pull request.

## Pull Request Workflow

1. **Open the PR early** — create the PR as soon as you have a first commit
   and mark it as a draft while work is in progress. This keeps the work
   visible and lets reviewers chime in early.
2. **Link the related issue** — reference the GitHub issue number in the PR
   description and work through the checklist in the pull request template at
   `.github/PULL_REQUEST_TEMPLATE.md` before requesting review.
3. **CI runs on every PR to `master`** — build, tests, and
   `dotnet format --verify-no-changes`. A red CI run blocks merging; fix it
   before asking for review.
4. **Address review feedback** — respond to comments, push fixes, and
   re-request review when ready.
5. **One change per PR** — each PR implements one GitHub issue (and one
   OpenSpec change). Do not mix unrelated work.

`master` is protected by CI: nothing merges without a green build, green
tests, and a clean `dotnet format --verify-no-changes`.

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

## Issue Templates

Search the existing issues before opening a new one to avoid duplicates. When
you do open an issue, use the corresponding template — GitHub picks them up
automatically:

- **Bugs** — use the bug report template. Provide clear steps to reproduce,
  the expected behavior, the actual behavior, and your environment (OS,
  browser, deployment environment).
- **Feature requests** — use the feature request template. Describe the
  problem you are trying to solve, the proposed solution, and any alternatives
  you considered.
