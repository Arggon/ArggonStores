---
spec_id: ci-test-retry-033
title: CI Test Retry
status: implemented
created: 2026-09-16
---

# Spec: CI Test Retry (ci-test-retry-033)

## Purpose

# ci-test-retry Specification

Protect release flow from transient test flakes: the CI unit/integration test step retries a failing run a single time so a non-deterministic failure does not block the `deploy` job on `master`, while genuine failures still block deploys and every retry is visible in the job log.

## Design

Migrated verbatim from `openspec/specs/ci-test-retry/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ci-test-retry` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: CI retries failed test steps once with visible reporting
The CI workflow unit/integration test step SHALL retry the test run a single time when it fails, and the retry SHALL be clearly identifiable in the job log (initially failed tests, retried outcome). A failure on both attempts SHALL fail the `ci` job and block the `deploy` job.

#### Scenario: Transient flake does not block deploy
- **WHEN** the test step fails on the first attempt and passes on the single retry
- **THEN** the CI job succeeds and the log explicitly records the retried failure

#### Scenario: Genuine failure still blocks deploy
- **WHEN** the test step fails on both the first attempt and the retry
- **THEN** the CI job fails and the `deploy` job does not run

### Verification checklist

- [ ] CI retries failed test steps once with visible reporting — scenarios below stay green

