# ADR-0020: Single-trunk `master` branching model

- **Status:** Accepted
- **Date:** 2026-12-15
- **Deciders:** Gonzalo (Product Owner)
- **Scope:** Repository trunk branch, pull request target, CI/CodeQL triggers, and GitHub branch protection ruleset.
- **Related:** #48, ADR-0019 (provider-neutral Compose deployment).

## Context

The repository previously maintained both `master` and `dev` references in contributor documentation (`CONTRIBUTING.md`), CI/CodeQL workflows (`.github/workflows/ci.yml`, `.github/workflows/codeql.yml`), CI runbooks (`docs/runbooks/ci-github-actions.md`), and the GitHub ruleset `"Protect master and dev"`. In practice, `dev` had fallen behind `master`, all active pull requests and Dependabot updates targeted `master`, and container image publishing (`.github/workflows/release.yml`) and production deployments (`.github/workflows/deploy.yml`) ran exclusively from `master`. Keeping a retired `dev` branch documented as an integration target risked misdirecting contributors and creating drift between branch protection rules and workflow triggers.

## Decision

1. **Single trunk on `master`.** `master` is the sole long-lived integration and release trunk of the repository. All topic branches are created from `master` and all pull requests target `master` directly.
2. **Retirement of `dev`.** The `dev` branch (`refs/heads/dev`) is retired and deleted from `origin`. Active workflow triggers (`.github/workflows/ci.yml`, `.github/workflows/codeql.yml`) and contributor/CI documentation (`CONTRIBUTING.md`, `docs/runbooks/ci-github-actions.md`) target `master` only. Historical snapshots and environment labels (such as `dev` environment settings or pre-retirement records) remain unchanged.
3. **GitHub ruleset `28495574` (`Protect master`).** Repository ruleset `28495574` is renamed from `"Protect master and dev"` to `"Protect master"` and covers `["refs/heads/master"]` only, without altering branch protection strength or release mechanics.

## Consequences

- Contributors have one unambiguous base and target branch (`master`), matching `.github/workflows/release.yml`, `.github/workflows/deploy.yml`, `.github/workflows/scorecard.yml`, and Dependabot.
- CI (`ci.yml`) and CodeQL (`codeql.yml`) run on pushes and pull requests targeting `master` only.
- The GitHub ruleset (`28495574`, `"Protect master"`) protects `refs/heads/master` without covering a non-existent `dev` branch.
