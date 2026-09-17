---
spec_id: infrastructure-docs-update-053
title: Infrastructure Docs Update
status: implemented
created: 2026-09-16
---

# Spec: Infrastructure Docs Update (infrastructure-docs-update-053)

## Purpose

This is a completed-refactor record: after the React frontend was removed, the documentation still advertised a two-frontend architecture, which misdirected contributors and agents. The cleanup made the docs describe the single-frontend (Blazor WASM) reality. Today the spec is the invariant guard that no active documentation references the removed React frontend, while the retired OpenSpec tree is preserved unmodified as history under `backup/2026-09-16/openspec/` (the original targets of this spec — `openspec/specs/orchestration/spec.md` and `spec/config.yaml` — now live only in that archive after the ArggonManager governance migration).

## Synopsis

Active top-level documentation (root `AGENTS.md`, `docs/`, `docs/specs/`) contains no React/Vite/`AddViteApp` references: `AGENTS.md` describes the `src/api/` + `src/blazor/` architecture and no npm/vite commands, and the active orchestration spec (`spec-orchestration-066`) references only the Blazor WASM POS frontend. Historical references survive only inside the archived OpenSpec tree and plans under `backup/`, which are never modified — editing them would falsify history, so any change touching `backup/` fails review.

## Acceptance criteria

### Requirement: Root AGENTS.md describes the single frontend

The root `AGENTS.md` file SHALL contain no React-specific content and SHALL describe the current architecture (`src/api/`, `src/blazor/`, `aspire/`, `src/shared/`).

#### Scenario: No React mentions in AGENTS.md
- **GIVEN** `AGENTS.md`
- **WHEN** I search case-insensitively for "react"
- **THEN** zero matches are found

#### Scenario: Architecture description shows a single frontend
- **GIVEN** `AGENTS.md`
- **WHEN** I read the project layout section
- **THEN** it shows `src/api/` and `src/blazor/` but NOT `src/web/`

#### Scenario: Commands section has no React commands
- **GIVEN** `AGENTS.md`
- **WHEN** I read the commands section
- **THEN** no npm/bun/vite commands are listed

### Requirement: Active specs reference only the Blazor frontend

The active capability specs under `docs/specs/` SHALL contain no React/Vite/`AddViteApp` references outside historical provenance notes.

#### Scenario: No React/Vite mentions in the orchestration spec
- **GIVEN** `docs/specs/spec-orchestration-066.md`
- **WHEN** I search for React, Vite, or AddViteApp
- **THEN** the only matches, if any, are historical provenance notes — no requirement or scenario references a React frontend

#### Scenario: Frontend scenarios reference only Blazor
- **GIVEN** the orchestration spec's frontend-related scenarios
- **WHEN** I read them
- **THEN** they reference only the Blazor WASM POS

### Requirement: Retired configuration trees preserved as archive

The retired OpenSpec tree (including the former orchestration spec and `spec/config.yaml`) SHALL NOT be modified; it is archived under `backup/2026-09-16/openspec/` as historical context and any active-documentation cleanup SHALL NOT rewrite it.

#### Scenario: Archive files unchanged
- **GIVEN** the repository
- **WHEN** I inspect `backup/2026-09-16/openspec/`
- **THEN** files containing React references still exist unmodified

#### Scenario: Cleanup does not falsify history
- **WHEN** a documentation change would edit files under `backup/`
- **THEN** the change fails review because archives are immutable history

### Verification checklist

- [ ] Root AGENTS.md describes the single frontend — case-insensitive search for "react" in `AGENTS.md` returns nothing; no `src/web/` in the layout; no npm/vite commands
- [ ] Active specs reference only the Blazor frontend — search `docs/specs/` for `react|vite|AddViteApp`; only provenance notes match
- [ ] Retired configuration trees preserved as archive — `backup/2026-09-16/openspec/` still contains the React-era files; no PR modifies `backup/`

*Migrated from `openspec/specs/infrastructure/docs-update.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`. Historical refactor-completion record (React removal, pre-2026); retained as an invariant guard. The former targets `openspec/specs/orchestration/spec.md` and `spec/config.yaml` now live only under the archive.*
