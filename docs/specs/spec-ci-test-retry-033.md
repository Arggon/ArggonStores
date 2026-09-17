---
spec_id: ci-test-retry-033
title: CI Test Retry
status: implemented
created: 2026-09-16
---

# Spec: CI Test Retry (ci-test-retry-033)

## Purpose

The integration test suite (Testcontainers PostgreSQL, E2E browsers) occasionally fails transiently in CI; a single flake must not block the release flow on `master`. Scope: the retry wrapper around the CI test step. Invariant: retry is mitigation only — it never masks a genuine failure, and every attempt is visible in the job log (root causes are tracked separately).

## Synopsis

The CI workflow wraps the unit/integration test step in `nick-fields/retry` with `max_attempts: 2`, so a failing test run is retried exactly once. Each attempt starts from a clean slate (existing `TestResults` directories are removed) so the coverage gate only aggregates reports from the successful attempt. A test step that fails on both attempts fails the `ci` job, which blocks the `deploy` job; attempt numbers and the initial failure remain visible in the step log.

## Acceptance criteria

### Requirement: CI retries failed test steps once with visible reporting
The CI workflow unit/integration test step SHALL retry the test run a single time when it fails, and the retry SHALL be clearly identifiable in the job log (initially failed tests, retried outcome). A failure on both attempts SHALL fail the `ci` job and block the `deploy` job.

#### Scenario: Transient flake does not block deploy
- **WHEN** the test step fails on the first attempt and passes on the single retry
- **THEN** the CI job succeeds and the log explicitly records the retried failure

#### Scenario: Coverage artifacts come from the successful attempt only
- **WHEN** the first attempt fails after writing coverage reports and the retry runs
- **THEN** the retry deletes all `TestResults` directories before re-running the tests
- **AND** the coverage gate aggregates only reports produced by the successful attempt

#### Scenario: Genuine failure still blocks deploy
- **WHEN** the test step fails on both the first attempt and the retry
- **THEN** the `ci` job fails and the `deploy` job does not run

### Verification checklist

- [ ] CI retries failed test steps once with visible reporting — `ci.yml` Test step uses `nick-fields/retry` with `max_attempts: 2`; a forced first-attempt failure recovers and the log shows both attempts
- [ ] Coverage artifacts come from the successful attempt only — the retry command begins with the `find tests ... rm -rf` cleanup of `TestResults`
- [ ] Genuine failure still blocks deploy — a test failure on both attempts fails `ci` and `deploy` never starts (`deploy` has `needs: ci`)

*Migrated from `openspec/specs/ci-test-retry/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
